using Siren.Components.MockServer.Models;
using Siren.Infrastructure;

namespace Siren.MockServer;

internal sealed class MockServerRepository(SirenDatabase database)
{
    public List<MockServerConfiguration> GetConfigurations() =>
        database.Run(db => db.GetCollection<PersistentMockServerConfiguration>().FindAll().Select(x => x.ToConfiguration()).ToList());

    public MockServerConfiguration? GetConfiguration(Guid id) =>
        database.Run(db => db.GetCollection<PersistentMockServerConfiguration>().FindOne(x => x.Id == id)?.ToConfiguration());

    public void UpsertConfiguration(MockServerConfiguration configuration) =>
        database.Run(db => db.GetCollection<PersistentMockServerConfiguration>().Upsert(PersistentMockServerConfiguration.Create(configuration)));

    public void DeleteConfiguration(Guid id) =>
        database.Run(db => db.GetCollection<PersistentMockServerConfiguration>().Delete(id));

    public void DeleteAllConfigurations() =>
        database.Run(db => db.GetCollection<PersistentMockServerConfiguration>().DeleteAll());
}
