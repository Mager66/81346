using ELPROCAD.DataAccess.Contracts.PDSX.Fields;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.PDSX.Fields
{
	public interface IObjectFieldDefinitionRepository
	{
		IObjectFieldDefinition? GetById(Guid projectId, Guid id);

		IObjectFieldDefinition? GetByKey(Guid projectId, string key);

		IReadOnlyList<IObjectFieldDefinition> GetAll(Guid projectId);

		(IObjectFieldDefinition? Value, ValidationResult Validation) Create(
			Guid projectId,
			string key,
			string displayName,
			ObjectFieldDataType dataType = ObjectFieldDataType.Text,
			string? unit = null,
			string? cadAttributeTag = null);

		(IObjectFieldDefinition? Value, ValidationResult Validation) Update(
			IObjectFieldDefinition entity);
	}
}
