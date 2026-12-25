using System;
using Siren.Components.Variables;
using Siren.Infrastructure;

namespace Siren.Variables
{
    public class VariablesService : IVariableService
    {
        private readonly VariableRepository _repository;

        public VariablesService(SirenDatabase database)
        {
            _repository = new VariableRepository(database);
        }

        public void CreateVariable(Variable variable)
        {
            _repository.CreateVariable(variable);
        }

        public void CreateVariables(List<Variable> variables)
        {
            _repository.CreateVariables(variables);
        }

        public void DeleteVariable(Guid id)
        {
            _repository.DeleteVariable(id);
        }

        public void DeleteVariables(List<Guid> ids)
        {
            _repository.DeleteVariables(ids);
        }

        public List<Siren.Components.Variables.Environment> GetEnvironments()
        {
            var variables = GetVariables();

            var environments = variables
                .GroupBy(v => v.Group)
                .Select(g => new Siren.Components.Variables.Environment
                {
                    Name = g.Key,
                    Variables = g.ToList()
                })
                .ToList();

            if (environments.Count == 0)
            {
                environments.Add(new Siren.Components.Variables.Environment
                {
                    Name = VariableGroups.SystemGroup,
                    Variables = new List<Variable>()
                });
            }

            return environments;
        }

        public List<Variable> GetVariables()
        {
            return _repository.GetVariables();
        }

        public void UpdateVariable(Variable variable)
        {
            _repository.UpdateVariable(variable);
        }

        public void UpdateVariables(List<Variable> variables)
        {
            _repository.UpdateVariables(variables);
        }
    }
}

