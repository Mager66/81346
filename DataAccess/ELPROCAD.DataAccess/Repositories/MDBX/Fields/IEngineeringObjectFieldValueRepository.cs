using ELPROCAD.DataAccess.Contracts.MDBX.Fields;
using ELPROCAD.DataAccess.Contracts.PDSX.Fields;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.MDBX.Fields
{
	public interface IEngineeringObjectFieldValueRepository
	{
		IEngineeringObjectFieldValue? GetByField(
			Guid engineeringObjectId,
			Guid fieldDefinitionId);

		IReadOnlyList<IEngineeringObjectFieldValue> GetByObjectId(Guid engineeringObjectId);

		(IEngineeringObjectFieldValue? Value, ValidationResult Validation) Create(
			Guid engineeringObjectId,
			IObjectFieldDefinition definition,
			string value);

		(IEngineeringObjectFieldValue? Value, ValidationResult Validation) Update(
			IEngineeringObjectFieldValue entity,
			IObjectFieldDefinition definition);

		ValidationResult Delete(IEngineeringObjectFieldValue entity);

		ValidationResult ApplyChanges(Guid projectId, Guid engineeringObjectId,	IReadOnlyCollection<(IObjectFieldDefinition Definition, string? Value)> changes);

		IReadOnlyList<IEngineeringObjectFieldValue> GetByObjectIds(IEnumerable<Guid> engineeringObjectIds);
	}
}
