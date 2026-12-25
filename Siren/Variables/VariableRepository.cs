using Siren.Components.Variables;
using Siren.Infrastructure;

namespace Siren.Variables
{
    internal sealed class VariableRepository(SirenDatabase database)
    {
        public void CreateVariable(Variable variable) => CreateVariables([variable]);

        public void CreateVariables(List<Variable> variables) => database.Run(db =>
        {
            var collection = db.GetCollection<PersistentVariable>();

            foreach (var variable in variables)
            {
                collection.Insert(PersistentVariable.Create(variable));
            }
        });

        public void UpdateVariable(Variable variable) => UpdateVariables([variable]);

        public void UpdateVariables(List<Variable> variables) => database.Run(db =>
        {
            var collection = db.GetCollection<PersistentVariable>();

            foreach (var variable in variables)
            {
                collection.Update(PersistentVariable.Create(variable));
            }
        });

        public void DeleteVariable(Guid id) => DeleteVariables([id]);

        public void DeleteVariables(List<Guid> ids) => database.Run(db =>
        {
            var collection = db.GetCollection<PersistentVariable>();

            foreach (var id in ids)
            {
                collection.Delete(id);
            }
        });

        public List<Variable> GetVariables() =>
            database.Run(db => db.GetCollection<PersistentVariable>().FindAll().Select(x => x.ToVariable()).ToList());
    }
}
