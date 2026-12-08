using DevExpress.Xpo;
using DevExpress.Xpo.DB.Exceptions;
using ELPROCAD.DataAccess.Contracts.MDBX.Fields;
using ELPROCAD.DataAccess.Contracts.PDSX.Fields;
using ELPROCAD.DataAccess.CRUD;
using ELPROCAD.DataAccess.Database;
using ELPROCAD.DataAccess.Models.MDBX.Fields;
using ELPROCAD.DataAccess.Models.MDBX.Objects;
using ELPROCAD.DataAccess.Validation;
using ELPROCAD.DataAccess.Validation.MDBX.Fields;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.MDBX.Fields
{
	internal sealed class EngineeringObjectFieldValueRepository	: IEngineeringObjectFieldValueRepository
	{
		private readonly Read _read;
		private readonly Create _create;
		private readonly Update _update;
		private readonly Delete _delete;
		private readonly IDatabaseAccess _database;

		internal EngineeringObjectFieldValueRepository(Read read, Create create, Update update, Delete delete, IDatabaseAccess database)
		{
			_read = read ?? throw new ArgumentNullException(nameof(read));
			_create = create ?? throw new ArgumentNullException(nameof(create));
			_update = update ?? throw new ArgumentNullException(nameof(update));
			_delete = delete ?? throw new ArgumentNullException(nameof(delete));
			_database = database ?? throw new ArgumentNullException(nameof(database));
		}

		public IEngineeringObjectFieldValue? GetByField(Guid engineeringObjectId, Guid fieldDefinitionId)
		{
			return _read.GetAll<EngineeringObjectFieldValue>(field =>
					field.EngineeringObjectId == engineeringObjectId &&
					field.FieldDefinitionId == fieldDefinitionId)
				.SingleOrDefault();
		}

		public IReadOnlyList<IEngineeringObjectFieldValue> GetByObjectId(Guid engineeringObjectId)
		{
			return _read.GetAll<EngineeringObjectFieldValue>(field =>
				field.EngineeringObjectId == engineeringObjectId);
		}

		public (IEngineeringObjectFieldValue? Value, ValidationResult Validation) Create(
			Guid engineeringObjectId,
			IObjectFieldDefinition definition,
			string value)
		{
			if (definition == null)
				throw new ArgumentNullException(nameof(definition));

			var input = new EngineeringObjectFieldValue
			{
				EngineeringObjectId = engineeringObjectId,
				FieldDefinitionId = definition.Id,
				Value = PrepareValue(value, definition.DataType)
			};

			var validator = new EngineeringObjectFieldValueValidator(definition);

			var result = _create.New(
				input,
				field => validator.Validate(field),
				(_, source, target) =>
				{
					target.Id = source.Id;
					target.EngineeringObjectId = source.EngineeringObjectId;
					target.FieldDefinitionId = source.FieldDefinitionId;
					target.Value = source.Value;
				},
				(unitOfWork, field) =>
				{
					var exists = new XPQuery<EngineeringObjectFieldValue>(unitOfWork)
						.Any(existing =>
							existing.EngineeringObjectId == field.EngineeringObjectId &&
							existing.FieldDefinitionId == field.FieldDefinitionId);

					if (exists)
					{
						return ValidationResults.Failure(
							nameof(IEngineeringObjectFieldValue.FieldDefinitionId),
							"The object already has a value for this field.");
					}

					return ValidateOwner(unitOfWork, field.EngineeringObjectId, definition.ProjectId);
				});

			return (result.Value, result.Validation);
		}

		public (IEngineeringObjectFieldValue? Value, ValidationResult Validation) Update(
			IEngineeringObjectFieldValue entity,
			IObjectFieldDefinition definition)
		{
			if (entity == null)
				throw new ArgumentNullException(nameof(entity));

			if (definition == null)
				throw new ArgumentNullException(nameof(definition));

			var input = new EngineeringObjectFieldValue
			{
				Id = entity.Id,
				EngineeringObjectId = entity.EngineeringObjectId,
				FieldDefinitionId = entity.FieldDefinitionId,
				Value = PrepareValue(entity.Value, definition.DataType),
				LoadedVersion = entity.LoadedVersion
			};

			var validator = new EngineeringObjectFieldValueValidator(definition);

			var result = _update.Save(
				input,
				field => validator.Validate(field),
				(_, source, target) => target.Value = source.Value,
				(unitOfWork, existing) =>
				{
					var identity = ValidateIdentity(existing, input);
					if (!identity.IsValid)
						return identity;

					return ValidateOwner(unitOfWork, existing.EngineeringObjectId, definition.ProjectId);
				});

			return (result.Value, result.Validation);
		}

		public ValidationResult Delete(IEngineeringObjectFieldValue entity)
		{
			if (entity == null)
				throw new ArgumentNullException(nameof(entity));

			return _delete.Remove<EngineeringObjectFieldValue>(
				entity.Id,
				entity.LoadedVersion,
				validateDatabase: (_, existing) => ValidateIdentity(existing, entity));
		}

		/// <summary>
		/// Applies all field changes for one object in a single transaction.
		/// A null value removes the stored field value.
		/// </summary>
		public ValidationResult ApplyChanges(Guid projectId, Guid engineeringObjectId, IReadOnlyCollection<(IObjectFieldDefinition Definition, string? Value)> changes)
		{
			if (changes == null)
				throw new ArgumentNullException(nameof(changes));

			if (projectId == Guid.Empty || engineeringObjectId == Guid.Empty)
			{
				return ValidationResults.Failure(
					nameof(IEngineeringObjectFieldValue.EngineeringObjectId),
					"A project and an engineering object are required.");
			}

			var pending = new Dictionary<Guid, string?>();

			foreach (var (definition, value) in changes)
			{
				if (definition == null || definition.Id == Guid.Empty || definition.ProjectId != projectId)
				{
					return ValidationResults.Failure(
						nameof(IEngineeringObjectFieldValue.FieldDefinitionId),
						"A field definition from the object's project is required.");
				}

				if (pending.ContainsKey(definition.Id))
				{
					return ValidationResults.Failure(
						nameof(IEngineeringObjectFieldValue.FieldDefinitionId),
						"Each field can be changed only once per operation.");
				}

				if (value == null)
				{
					pending.Add(definition.Id, null);
					continue;
				}

				var input = new EngineeringObjectFieldValue
				{
					EngineeringObjectId = engineeringObjectId,
					FieldDefinitionId = definition.Id,
					Value = PrepareValue(value, definition.DataType)
				};

				var validation = new EngineeringObjectFieldValueValidator(definition).Validate(input);
				if (!validation.IsValid)
					return validation;

				pending.Add(definition.Id, input.Value);
			}

			if (pending.Count == 0)
				return new ValidationResult();

			try
			{
				return _database.ExecuteExplicit(unitOfWork =>
				{
					var ownerValidation = ValidateOwner(unitOfWork, engineeringObjectId, projectId);
					if (!ownerValidation.IsValid)
						return ownerValidation;

					var stored = new XPQuery<EngineeringObjectFieldValue>(unitOfWork)
						.Where(field => field.EngineeringObjectId == engineeringObjectId)
						.ToDictionary(field => field.FieldDefinitionId);

					var hasChanges = false;

					foreach (var change in pending)
					{
						stored.TryGetValue(change.Key, out var field);

						if (change.Value == null)
						{
							if (field != null)
							{
								unitOfWork.Delete(field);
								hasChanges = true;
							}

							continue;
						}

						if (field != null && string.Equals(field.Value, change.Value, StringComparison.Ordinal))
							continue;

						field ??= new EngineeringObjectFieldValue
						{
							EngineeringObjectId = engineeringObjectId,
							FieldDefinitionId = change.Key
						};

						field.Value = change.Value;
						unitOfWork.Save(field);
						hasChanges = true;
					}

					if (hasChanges)
					{
						unitOfWork.CommitChanges();
						unitOfWork.CommitTransaction();
					}

					return new ValidationResult();
				});
			}
			catch (LockingException)
			{
				return ValidationResults.Failure(
					string.Empty, "The object or its fields changed during saving. Analyze again.");
			}
			catch (Exception exception) when (VistaDbErrors.IsDuplicateKey(exception))
			{
				return ValidationResults.Failure(
					nameof(IEngineeringObjectFieldValue.FieldDefinitionId),
					"A field value was created by another operation. Analyze again.");
			}
		}

		public IReadOnlyList<IEngineeringObjectFieldValue> GetByObjectIds(IEnumerable<Guid> engineeringObjectIds)
		{
			if (engineeringObjectIds == null)
				throw new ArgumentNullException(nameof(engineeringObjectIds));

			var ids = engineeringObjectIds.Distinct().ToArray();

			if (ids.Length == 0)
				return Array.Empty<IEngineeringObjectFieldValue>();

			return _read.GetAll<EngineeringObjectFieldValue>(field =>
				ids.Contains(field.EngineeringObjectId));
		}

		private static ValidationResult ValidateIdentity(EngineeringObjectFieldValue existing, IEngineeringObjectFieldValue input)
		{
			if (existing.EngineeringObjectId != input.EngineeringObjectId)
			{
				return ValidationResults.Failure(
					nameof(IEngineeringObjectFieldValue.EngineeringObjectId),
					"The field value belongs to another engineering object.");
			}

			if (existing.FieldDefinitionId != input.FieldDefinitionId)
			{
				return ValidationResults.Failure(
					nameof(IEngineeringObjectFieldValue.FieldDefinitionId),
					"The field value belongs to another field definition.");
			}

			return new ValidationResult();
		}

		private static ValidationResult ValidateOwner(UnitOfWork unitOfWork, Guid engineeringObjectId, Guid projectId)
		{
			var entity = unitOfWork.GetObjectByKey<EngineeringObject>(engineeringObjectId);

			if (entity == null || entity.IsMarkedForDeletion || entity.ProjectId != projectId)
			{
				return ValidationResults.Failure(
					nameof(IEngineeringObjectFieldValue.EngineeringObjectId),
					"An active engineering object in the field definition's project is required.");
			}

			// Include concurrent changes to the owning object in the MDBX commit check.
			DependencyVersions.Touch(unitOfWork, new[] { entity });

			return new ValidationResult();
		}

		private static string PrepareValue(string? value, ObjectFieldDataType dataType)
		{
			var text = value ?? string.Empty;
			return dataType == ObjectFieldDataType.Decimal ? text.Trim() : text;
		}
	}
}
