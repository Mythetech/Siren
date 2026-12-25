using Microsoft.Extensions.Logging;
using Siren.Components.History;
using Siren.Infrastructure;

namespace Siren.History
{
    internal sealed class HistoryRepository(SirenDatabase database)
    {
        public void UpsertHistoryRecord(HistoryRecord record) =>
            database.Run(db => db.GetCollection<PersistentHistoryRecord>().Insert(PersistentHistoryRecord.Create(record)));

        public List<HistoryRecord> GetHistoryRecords(ILogger? logger = null) => database.Run(db =>
        {
            try
            {
                return db.GetCollection<PersistentHistoryRecord>().FindAll().Select(x => x.ToHistoryRecord()).ToList();
            }
            catch (Exception ex)
            {
                logger?.LogError(ex, "Error loading history records from database");
                return [];
            }
        });

        public void DeleteAllHistoryRecords() =>
            database.Run(db => db.GetCollection<PersistentHistoryRecord>().DeleteAll());
    }
}
