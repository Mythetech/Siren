using System;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi.Models;
using Siren.Components.Collections;
using Siren.Components.Http;
using Siren.Components.Http.Models;
using Siren.Infrastructure;

namespace Siren.Collections
{
    public class CollectionsService : ICollectionsService
    {
        // A collection is stored as one record, which the database limits to 16 MB
        private const int MaxSchemasLength = 4_000_000;
        private const int MaxSchemaLength = 64_000;

        private readonly ILogger<CollectionsService> _logger;
        private readonly IHttpClientFactory _factory;
        private readonly CollectionsRepository _repository;

        public CollectionsService(ILogger<CollectionsService> logger, IHttpClientFactory factory, SirenDatabase database)
        {
            _logger = logger;
            _factory = factory;
            _repository = new CollectionsRepository(database);
        }

        private List<Collection>? _collections;

        // The MCP server adds requests from its own thread while the panel reads and saves them
        private readonly Lock _gate = new();

        public ILogger<CollectionsService> Logger => _logger;

        public event Action<List<Collection>>? CollectionsChanged;

        private List<Collection> LoadCollections()
        {
            if (_collections != null)
                return _collections;

            return _collections = _repository.GetCollections();
        }

        private void AddCollection(Collection collection)
        {
            lock (_gate)
            {
                _collections ??= LoadCollections();

                try
                {
                    _collections.Add(collection);

                    _repository.UpsertCollection(collection);

                    CollectionsChanged?.Invoke(_collections);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error upserting collection");
                }

                _logger.LogInformation("Added collection");
            }
        }

        public List<Collection> GetCollections()
        {
            lock (_gate)
            {
                _collections ??= LoadCollections();

                return _collections.OrderByDescending(x => x.Id).ToList();
            }
        }

        public Collection CreateCollection(string name, HttpRequest[]? requests)
        {
            var collection = Collection.Create(name, requests);

            AddCollection(collection);

            return collection;
        }

        public void AddRequestToCollection(Guid id, HttpRequest req)
        {
            lock (_gate)
            {
                var collection = _collections.FirstOrDefault(c => c.Id == id);

                if (collection != null)
                {
                    collection.Requests ??= new();
                    collection.Requests.Add(req);
                    _repository.UpsertCollection(collection);
                }
            }
        }

        public void RemoveRequestFromCollection(Guid id, Guid requestId)
        {
            lock (_gate)
            {
                if (_collections == null)
                {
                    _logger.LogWarning("Tried to remove collection but no collections exist, {CollectionId}", id);
                    return;
                }

                var collection = _collections.FirstOrDefault(c => c.Id == id);

                if (collection == null)
                {
                    _logger.LogError("Collection does not exist {CollectionId}", id);
                }

                if (collection != null && collection?.Requests?.Count > 0)
                {
                    var request = collection.Requests.FirstOrDefault(r => r.Id == requestId);

                    if (request != null)
                    {
                        collection.Requests.Remove(request);
                        _repository.UpsertCollection(collection);
                    }
                }
            }
        }

        public Collection GetCollection(Guid id)
        {
            lock (_gate)
            {
                return _collections.FirstOrDefault(c => c.Id == id);
            }
        }

        public void DeleteCollection(Guid id)
        {
            lock (_gate)
            {
                var collection = _collections.FirstOrDefault(c => c.Id == id);

                if (collection != null)
                {
                    _collections.Remove(collection);
                    _repository.DeleteCollection(id);
                }
            }
        }

        public void DeleteCollections()
        {
            lock (_gate)
            {
                _collections = new();

                _repository.DeleteCollections();
            }
        }

        public void UpdateCollection(Collection collection)
        {
            lock (_gate)
            {
                var existingCollection = _collections.FirstOrDefault(c => c.Id == collection.Id);

                if (existingCollection != null)
                {
                    existingCollection.Name = collection.Name;
                    existingCollection.Requests = collection.Requests;

                    _repository.UpsertCollection(existingCollection);

                    CollectionsChanged?.Invoke(_collections);
                }
            }
        }

        public async Task<Collection> ImportFromOpenApiSpec(string specUrl)
        {
            // Fetch the OpenAPI spec
            var httpClient = _factory.CreateClient();
            var spec = await httpClient.GetStringAsync(specUrl);

            // Parse the spec
            var openApiDocument = new Microsoft.OpenApi.Readers.OpenApiStringReader().Read(spec, out var diagnostics);

            // Get the base URL from the specUrl
            var baseUri = new Uri(specUrl);
            var baseUrl = $"{baseUri.Scheme}://{baseUri.Host}";

            if (baseUri.Port != 80 && baseUri.Port != 443)
            {
                baseUrl += $":{baseUri.Port}";
            }

            var bodies = openApiDocument.Paths.Values.SelectMany(path => path.Operations.Values).Count(operation => OpenApiSchemaWriter.BodySchema(operation) != null);
            var maxSchemaLength = Math.Min(MaxSchemaLength, MaxSchemasLength / Math.Max(1, bodies));

            var times = new SpecTimes(spec);

            List<HttpRequest> requests = new();
            // Iterate over the paths in the spec
            foreach (var pathItem in openApiDocument.Paths)
            {
                // Iterate over the operations in each path
                foreach (var operation in pathItem.Value.Operations)
                {
                    Uri fullUri = new Uri(new Uri(baseUrl), pathItem.Key);

                    var httpRequest = new HttpRequest
                    {
                        Method = new HttpMethod(operation.Key.ToString()),
                        RequestUri = fullUri.ToString(),
                        DisplayUri = pathItem.Key,
                        BodySchema = ReadBodySchema(operation.Value, maxSchemaLength, times),
                    };

                    // Add the HttpRequest to the collection
                    requests.Add(httpRequest);
                }
            }

            var collection = Collection.Create(specUrl.Replace("http://", "").Replace("https://", ""), requests.ToArray());

            return collection;
        }

        // The request is worth having without it, so a schema that can't be written doesn't stop the import
        private string? ReadBodySchema(OpenApiOperation operation, int maxLength, SpecTimes times)
        {
            try
            {
                return OpenApiSchemaWriter.BodySchema(operation) is { } schema ? OpenApiSchemaWriter.Write(schema, maxLength, times) : null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read the body schema of an imported request");
                return null;
            }
        }
    }
}


