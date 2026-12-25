using Siren.Components.Collections;
using Siren.Infrastructure;

namespace Siren.Collections
{
    internal sealed class CollectionsRepository(SirenDatabase database)
    {
        public void UpsertCollection(Collection collection) =>
            database.Run(db => db.GetCollection<PersistentCollection>().Upsert(PersistentCollection.Create(collection)));

        public List<Collection> GetCollections() =>
            database.Run(db => db.GetCollection<PersistentCollection>().FindAll().Select(x => x.ToCollection()).ToList());

        public void DeleteCollections() =>
            database.Run(db => db.GetCollection<PersistentCollection>().DeleteAll());

        public void DeleteCollection(Guid id) =>
            database.Run(db => db.GetCollection<PersistentCollection>().Delete(id));
    }
}
