using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.PDSX.Fields;
using ELPROCAD.DataAccess.CRUD;
using ELPROCAD.DataAccess.Models.PDSX.Fields;
using ELPROCAD.DataAccess.Models.PDSX.ProjectData;
using ELPROCAD.DataAccess.Validation;
using ELPROCAD.DataAccess.Validation.PDSX.Fields;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.PDSX.Fields
{
	internal sealed class ObjectFieldDefinitionRepository : IObjectFieldDefinitionRepository
	{
		private readonly Read _read;
		private readonly Create _create;
		private readonly Update _update;
		private readonly ObjectFieldDefinitionValidator _validator = new();

		internal ObjectFieldDefinitionRepository(Read read, Create create, Update update)
		{
			_read = read ?? throw new ArgumentNullException(nameof(read));
			_create = create ?? throw new ArgumentNullException(nameof(create));
			_update = update ?? throw new ArgumentNullException(nameof(update));
		}

		public IObjectFieldDefinition? GetById(Guid projectId, Guid id)
		{
			var field = _read.GetById<ObjectFieldDefinition>(id);
			return field?.ProjectId == projectId ? field : null;
		}

		public IObjectFieldDefinition? GetByKey(Guid projectId, string key)
		{
			var normalizedKey = NormalizeKey(key);
			if (normalizedKey.Length == 0)
				return null;

			return _read.GetAll<ObjectFieldDefinition>(field =>
				field.ProjectId == projectId && field.Key == normalizedKey)
				.SingleOrDefault();
		}

		public IReadOnlyList<IObjectFieldDefinition> GetAll(Guid projectId)
		{
			return _read.GetAll<ObjectFieldDefinition>(field => field.ProjectId == projectId)
				.OrderBy(field => field.Key, StringComparer.OrdinalIgnoreCase)
				.Cast<IObjectFieldDefinition>()
				.ToList()
				.AsReadOnly();
		}

		public (IObjectFieldDefinition? Value, ValidationResult Validation) Create(
			Guid projectId,
			string key,
			string displayName,
			ObjectFieldDataType dataType = ObjectFieldDataType.Text,
			string? unit = null,
			string? cadAttributeTag = null)
		{
			var input = new ObjectFieldDefinition
			{
				ProjectId = projectId,
				Key = NormalizeKey(key),
				DisplayName = displayName?.Trim() ?? string.Empty,
				DataType = dataType,
				Unit = NormalizeOptionalText(unit),
				CadAttributeTag = NormalizeOptionalText(cadAttributeTag)
			};

			var result = _create.New(
				input,
				field => _validator.Validate(field),
				(unitOfWork, source, target) =>
				{
					target.Id = source.Id;
					target.ProjectId = source.ProjectId;
					target.Key = source.Key;
					CopyEditableValues(unitOfWork, source, target);
				},
				ValidateCreation);

			return (result.Value, result.Validation);
		}

		public (IObjectFieldDefinition? Value, ValidationResult Validation) Update(IObjectFieldDefinition entity)
		{
			if (entity == null)
				throw new ArgumentNullException(nameof(entity));

			var input = new ObjectFieldDefinition
			{
				Id = entity.Id,
				ProjectId = entity.ProjectId,
				Key = entity.Key,
				DisplayName = entity.DisplayName?.Trim() ?? string.Empty,
				DataType = entity.DataType,
				Unit = NormalizeOptionalText(entity.Unit),
				CadAttributeTag = NormalizeOptionalText(entity.CadAttributeTag),
				LoadedVersion = entity.LoadedVersion
			};

			var result = _update.Save(
				input,
				field => _validator.Validate(field),
				CopyEditableValues,
				(_, existing) => ValidateIdentity(existing, input));

			return (result.Value, result.Validation);
		}

		private static ValidationResult ValidateCreation(UnitOfWork unitOfWork,	ObjectFieldDefinition input)
		{
			if (unitOfWork.GetObjectByKey<Project>(input.ProjectId) == null)
			{
				return ValidationResults.Failure(
					nameof(IObjectFieldDefinition.ProjectId),
					"The project does not exist.");
			}

			var exists = new XPQuery<ObjectFieldDefinition>(unitOfWork).Any(field =>
				field.ProjectId == input.ProjectId && field.Key == input.Key);

			return exists
				? ValidationResults.Failure(
					nameof(IObjectFieldDefinition.Key),
					"The field key is already in use in this project.")
				: new ValidationResult();
		}

		private static ValidationResult ValidateIdentity(ObjectFieldDefinition existing, ObjectFieldDefinition input)
		{
			if (existing.ProjectId != input.ProjectId)
			{
				return ValidationResults.Failure(
					nameof(IObjectFieldDefinition.ProjectId),
					"The field definition belongs to another project.");
			}

			if (!string.Equals(existing.Key, input.Key, StringComparison.Ordinal))
			{
				return ValidationResults.Failure(
					nameof(IObjectFieldDefinition.Key),
					"The field key cannot be changed.");
			}

			return new ValidationResult();
		}

		private static void CopyEditableValues(UnitOfWork unitOfWork, ObjectFieldDefinition source,	ObjectFieldDefinition target)
		{
			target.DisplayName = source.DisplayName;
			target.DataType = source.DataType;
			target.Unit = source.Unit;
			target.CadAttributeTag = source.CadAttributeTag;
		}

		private static string NormalizeKey(string? key) =>
			key?.Trim().ToUpperInvariant() ?? string.Empty;

		private static string? NormalizeOptionalText(string? value)
		{
			var trimmed = value?.Trim();
			return string.IsNullOrEmpty(trimmed) ? null : trimmed;
		}
	}
}
