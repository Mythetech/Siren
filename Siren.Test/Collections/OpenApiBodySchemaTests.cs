using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.OpenApi.Models;
using Microsoft.OpenApi.Readers;
using NSubstitute;
using Shouldly;
using Siren.Collections;
using Siren.Infrastructure;
using Siren.Components.Editing.Json;
using Siren.Components.Http.Models;

namespace Siren.Test.Collections;

public class OpenApiBodySchemaTests
{
    private const string Pets = """
        {
          "openapi": "3.0.3",
          "info": { "title": "Pets", "version": "1" },
          "paths": {
            "/pets": {
              "get": { "responses": {} },
              "post": {
                "requestBody": { "content": {
                  "application/xml": { "schema": { "type": "string" } },
                  "application/json": { "schema": { "$ref": "#/components/schemas/Pet" } }
                } },
                "responses": {}
              }
            },
            "/pets/bulk": {
              "post": {
                "requestBody": { "content": { "application/json": { "schema": { "type": "array", "items": { "$ref": "#/components/schemas/Pet" } } } } },
                "responses": {}
              }
            }
          },
          "components": { "schemas": {
            "Pet": {
              "type": "object",
              "required": ["name"],
              "properties": {
                "id": { "type": "integer", "format": "int64", "readOnly": true },
                "name": { "type": "string", "example": "Rex" },
                "status": { "type": "string", "enum": ["available", "sold"], "description": "Where it is" },
                "owner": { "$ref": "#/components/schemas/Owner" },
                "mother": { "$ref": "#/components/schemas/Pet" }
              }
            },
            "Owner": { "allOf": [
              { "$ref": "#/components/schemas/Named" },
              { "type": "object", "properties": { "phone": { "type": "string", "nullable": true } } }
            ] },
            "Named": { "type": "object", "properties": { "fullName": { "type": "string" } } }
          } }
        }
        """;

    private const string Swagger = """
        {
          "swagger": "2.0",
          "info": { "title": "Pets", "version": "1" },
          "consumes": ["application/json"],
          "paths": { "/pets": { "post": {
            "parameters": [ { "in": "body", "name": "body", "schema": { "$ref": "#/definitions/Pet" } } ],
            "responses": {}
          } } },
          "definitions": { "Pet": { "type": "object", "properties": { "name": { "type": "string" } } } }
        }
        """;

    private const string Gaps = """
        openapi: 3.0.3
        info: { title: Gaps, version: '1' }
        paths:
          /empty:
            post:
              requestBody:
                content:
                  application/json:
              responses: {}
          /orders:
            post:
              requestBody:
                content:
                  application/json:
                    schema:
                      type: object
                      properties:
                        nothing:
                        placed: { type: string, format: date-time, example: '2024-05-01T10:00:00Z' }
                        shipped: { type: string, format: date-time, example: '2024-05-01T11:00:00.25+02:00' }
                        local: { type: string, format: date-time, example: '2024-05-01T12:00:00' }
                        plain:
                          type: string
                          format: date-time
                          example: 2024-05-01T13:00:00.000Z
                        utc: { type: string, format: date-time, example: '2024-05-01T14:00:00+00:00' }
                        nested: { type: object, example: { at: '2024-05-01 15:00' } }
              responses: {}
        """;

    private static async Task<List<HttpRequest>> ImportAsync(string spec)
    {
        var clients = Substitute.For<IHttpClientFactory>();
        clients.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(new Respond(spec)));
        var service = new CollectionsService(NullLogger<CollectionsService>.Instance, clients, new SirenDatabase(Path.Combine(Path.GetTempPath(), "unused.db"), NullLogger<SirenDatabase>.Instance));

        return (await service.ImportFromOpenApiSpec("https://api.example.com/openapi.json")).Requests;
    }

    private static JsonSchemaPart Schema(HttpRequest request) => JsonSchema.TryParse(request.BodySchema).ShouldNotBeNull().Root;

    private static string[] Names(JsonSchemaPart part) => [.. part.Properties.Select(p => p.Name)];

    private static OpenApiSchema Component(string name)
        => new OpenApiStringReader().Read(Pets, out _).Components.Schemas[name];

    [Fact(DisplayName = "An imported request knows its JSON body's schema, through every reference")]
    public async Task Import_KeepsTheSchema()
    {
        var requests = await ImportAsync(Pets);
        var pet = Schema(requests.Single(r => r.DisplayUri == "/pets" && r.Method == HttpMethod.Post));

        Names(pet).ShouldBe(["name", "status", "owner", "mother"]);
        pet.Properties.Single(p => p.IsRequired).Name.ShouldBe("name");
        pet.Property("name").Values.Select(v => v.Json).ShouldBe(["\"Rex\""]);
        pet.Property("status").Values.Select(v => v.Json).ShouldBe(["\"available\"", "\"sold\""]);
        pet.Property("status").Description.ShouldBe("Where it is");
        Names(pet.Property("mother").Property("mother").Property("owner")).ShouldBe(["fullName", "phone"]);
        pet.Property("owner").Property("phone").Types.ShouldBe(["string", "null"]);
    }

    [Fact(DisplayName = "A schema that isn't named is kept too, and a request without a body has none")]
    public async Task Import_InlineAndMissing()
    {
        var requests = await ImportAsync(Pets);

        Names(Schema(requests.Single(r => r.DisplayUri == "/pets/bulk")).Item(0)).ShouldContain("status");
        requests.Single(r => r.Method.Method.Equals("GET", StringComparison.OrdinalIgnoreCase)).BodySchema.ShouldBeNull();
    }

    [Fact(DisplayName = "A Swagger 2 body has its schema as well")]
    public async Task Import_Swagger()
        => Names(Schema((await ImportAsync(Swagger)).ShouldHaveSingleItem())).ShouldBe(["name"]);

    [Fact(DisplayName = "A media type or a property with nothing in it is passed over")]
    public async Task Import_Gaps()
    {
        var requests = await ImportAsync(Gaps);

        requests.Single(r => r.DisplayUri == "/empty").BodySchema.ShouldBeNull();
        Names(Schema(requests.Single(r => r.DisplayUri == "/orders"))).ShouldBe(["placed", "shipped", "local", "plain", "utc", "nested"]);
    }

    [Theory(DisplayName = "An example that is a time is kept as it is written")]
    [InlineData("placed", "\"2024-05-01T10:00:00Z\"")]
    [InlineData("shipped", "\"2024-05-01T11:00:00.25+02:00\"")]
    [InlineData("local", "\"2024-05-01T12:00:00\"")]
    [InlineData("plain", "\"2024-05-01T13:00:00.000Z\"")]
    [InlineData("utc", "\"2024-05-01T14:00:00+00:00\"")]
    [InlineData("nested", "{\"at\":\"2024-05-01 15:00\"}")]
    public async Task Import_Times(string name, string expected)
        => Schema((await ImportAsync(Gaps)).Single(r => r.DisplayUri == "/orders")).Property(name).Values.Select(v => v.Json).ShouldBe([expected]);

    [Fact(DisplayName = "What doesn't fit is left out from the far end")]
    public void Write_StaysInBudget()
    {
        var times = new SpecTimes(Pets);
        var whole = OpenApiSchemaWriter.Write(Component("Pet"), int.MaxValue, times)!;
        var part = OpenApiSchemaWriter.Write(Component("Pet"), whole.Length - 5, times)!;

        part.Length.ShouldBeLessThanOrEqualTo(whole.Length - 5);
        var pet = JsonSchema.TryParse(part)!.Root;
        Names(pet).ShouldContain("status");
        Names(pet.Property("owner")).ShouldBe(["phone"]);
        OpenApiSchemaWriter.Write(Component("Pet"), 50, times).ShouldBeNull();
    }

    [Fact(DisplayName = "A copy of a request keeps the schema")]
    public void Copy_KeepsTheSchema()
        => new HttpRequest { Method = HttpMethod.Post, BodySchema = "{}" }.Copy().BodySchema.ShouldBe("{}");

    private sealed class Respond(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
    }
}
