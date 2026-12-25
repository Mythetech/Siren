using System;
using Microsoft.Extensions.Logging;
using Siren.Components.History;
using Siren.Infrastructure;

namespace Siren.History
{
    public class HistoryService : IHistoryService
    {
        private readonly ILogger<HistoryService> _logger;
        private readonly HistoryRepository _repository;
        private readonly SirenDatabase _database;

        public HistoryService(ILogger<HistoryService> logger, SirenDatabase database)
        {
            _logger = logger;
            _database = database;
            _repository = new HistoryRepository(database);
        }

        private List<HistoryRecord>? _history;

        // History is read in the background while a send adds to it, and the first read opens the database file
        private readonly Lock _gate = new();

        public ILogger<HistoryService> Logger => _logger;

        public string? ReadProblem { get; private set; }

        public event Action<List<HistoryRecord>>? HistoryRecordsChanged;

        private List<HistoryRecord> LoadHistory()
        {
            if (_history != null)
                return _history;

            _history = _repository.GetHistoryRecords(_logger);

            if (_history == null)
            {
                ReadProblem = "Your saved history can't be read, and new requests may not be kept in it.";

                if (_database.TryKeepDamagedCopy())
                    ReadProblem += $" Siren kept a copy of its data file at {_database.DamagedCopyPath}";
            }

            return _history ??= [];
        }

        public void AddHistoryRecord(HistoryRecord record)
        {
            lock (_gate)
            {
                try
                {
                    _history ??= LoadHistory();
                    _history.Add(record);

                    _repository.UpsertHistoryRecord(record);

                    HistoryRecordsChanged?.Invoke(_history);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error upserting history record");
                }
            }

            _logger.LogInformation("Added history record");
        }

        public List<HistoryRecord> GetHistory()
        {
            lock (_gate)
            {
                _history ??= LoadHistory();

                return _history.OrderByDescending(x => x.Timestamp).ToList();
            }
        }

        public void DeleteAllHistoryRecords()
        {
            lock (_gate)
            {
                _history ??= LoadHistory();

                try
                {
                    _repository.DeleteAllHistoryRecords();

                    _history.Clear();

                    HistoryRecordsChanged?.Invoke(_history);
                }
                catch (Exception ex) when (ex is not TimeoutException)
                {
                    _logger.LogError(ex, "Error deleting all history records");
                }
            }

            _logger.LogInformation("Deleted all history records");
        }
    }
}

