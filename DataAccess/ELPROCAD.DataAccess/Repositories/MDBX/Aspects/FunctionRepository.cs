using DevExpress.Xpo;
using ELPROCAD.DataAccess.Changes.Functions;
using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;
using ELPROCAD.DataAccess.Contracts.MDBX.Objects;
using ELPROCAD.DataAccess.CRUD;
using ELPROCAD.DataAccess.CRUD.Aspects;
using ELPROCAD.DataAccess.Database;
using ELPROCAD.DataAccess.Models.MDBX.Aspects;
using ELPROCAD.DataAccess.Models.MDBX.Objects;
using ELPROCAD.DataAccess.Validation;
using ELPROCAD.DataAccess.Validation.MDBX.Aspects;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.MDBX.Aspects
{
	internal sealed class FunctionRepository : IFunctionRepository
	{
		private readonly Read _read;
		private readonly Create _create;
		private readonly Update _update;
		private readonly Delete _delete;
		private readonly MoveFunction _move;
		private readonly AspectNodeValidator _validator = new();
		FunctionChangeWriter _changeWriter;

		internal FunctionRepository(Read read, Create create, Update update, Delete delete, MoveFunction move, FunctionChangeWriter changeWriter)
		{
			_read = read ?? throw new ArgumentNullException(nameof(read));
			_create = create ?? throw new ArgumentNullException(nameof(create));
			_update = update ?? throw new ArgumentNullException(nameof(update));
			_delete = delete ?? throw new ArgumentNullException(nameof(delete));
			_move = move ?? throw new ArgumentNullException(nameof(move));
			_changeWriter = changeWriter ?? throw new ArgumentNullException(nameof(changeWriter));
		}

		public IFunction? GetById(Guid id) => _read.GetById<Function>(id);

		public IReadOnlyList<IFunction> GetRoots(Guid projectId)
		{
			return OrderByDesignation(
				_read.GetAll<Function>(
					entity => entity.ProjectId == projectId
					&& entity.ParentId == null));
		}

		public IReadOnlyList<IFunction> GetChildren(Guid parentId)
		{
			return OrderByDesignation(
				_read.GetAll<Function>(
					entity => entity.ParentId == parentId));
		}

		public IReadOnlyList<IFunction> GetByProjectId(Guid projectId)
		{
			return _read.GetAll<Function>(
					entity => entity.ProjectId == projectId)
				.OrderBy(entity => entity.Depth)
				.ThenBy(
					entity => entity.Designation,
					StringComparer.OrdinalIgnoreCase)
				.Cast<IFunction>()
				.ToList()
				.AsReadOnly();
		}
		

		public (IFunction? Value, ValidationResult Validation) Create(Guid projectId, string designation, Guid? parentId = null)
		{
			var input = new Function
			{
				ProjectId = projectId,
				Designation = designation,
				ParentId = parentId
			};

			var result = _create.New(
				input,
				entity => _validator.Validate(entity),
				CopyFunction,
				ValidateCreation);

			return (result.Value, result.Validation);
		}

		public(IFunction? Value, ValidationResult Validation) Update(IFunction entity)
		{
			if (entity == null)
				throw new ArgumentNullException(nameof(entity));

			var input = new Function
			{
				Id = entity.Id,
				ProjectId = entity.ProjectId,
				Designation = entity.Designation,
				ParentId = entity.ParentId,
				Depth = entity.Depth,
				RepresentedByObjectId = entity.RepresentedByObjectId,
				LoadedVersion = entity.LoadedVersion
			};

			var result = _update.Save(
				input,
				entity => _validator.Validate(entity),
				CopyChanges,
				(uow, existing) =>
				{
					if (input.ProjectId != existing.ProjectId)
						return ValidationResults.Failure(
							nameof(IFunction.ProjectId),
							"Changing the project is not supported by this operation.");

					if (input.ParentId != existing.ParentId || input.Depth != existing.Depth)
						return ValidationResults.Failure(
							nameof(IFunction.ParentId),
							"Changing the node's position is not supported by this operation.");

					if (input.RepresentedByObjectId != existing.RepresentedByObjectId)
						return ValidationResults.Failure(
							nameof(IFunction.RepresentedByObjectId),
							"Changing the representing object is not supported by this operation.");

					var duplicate = new XPQuery<Function>(uow)
					.Any(item =>
					item.ParentId == existing.ParentId &&
					item.ProjectId == existing.ProjectId &&
					item.Designation == existing.Designation &&
					item.Id != existing.Id);

					return duplicate
					? ValidationResults.Failure(
						nameof(IFunction.Designation),
						"The designation is already used under this parent in the project.")
					: new ValidationResult();
				});
			return (result.Value, result.Validation);
		}

		public ValidationResult Delete(IFunction function)
		{
			if(function == null)
				throw new ArgumentNullException(nameof(function));

			return _delete.Remove<Function>(
				function.Id,
				function.LoadedVersion,
				validateDatabase: (uow, existing) =>
				{
					var hasChildren = new XPQuery<Function>(uow)
					.Any(item => item.ParentId == existing.ParentId);

					if (hasChildren)
						return ValidationResults.Failure(
							string.Empty,
							"The function cannot be deleted while it contains child locations.");

					var hasObjects = new XPQuery<EngineeringObject>(uow)
					.Any(item => item.FunctionId == existing.Id);

					if (hasObjects)
						return ValidationResults.Failure(
							string.Empty,
							"The function cannot be deleted while engineering objects belong to it.");

					if (existing.RepresentedByObjectId.HasValue)
						return ValidationResults.Failure(
							nameof(IFunction.RepresentedByObjectId),
							"The function cannot be deleted while it is represented by an engineering object.");

					return new ValidationResult();
				});
		}

		public(IFunction? Value, ValidationResult Validation) SetRepresentingObject(IFunction function, Guid? objectId)
		{
			if(function == null) 
				throw new ArgumentNullException(nameof (function));

			if(objectId.HasValue && objectId.Value == Guid.Empty)
				return (null, ValidationResults.Failure(
					nameof(IFunction.RepresentedByObjectId),
					"The representing object identifier must not be an empty GUID."));

			var input = new Function
			{
				Id = function.Id,
				LoadedVersion = function.LoadedVersion
			};

			var result = _update.Save(
				input,
				_ => new ValidationResult(),
				(uow, source, target) =>
				{
					target.RepresentedByObjectId = objectId;
				},
				(uow, exixting) =>
				{
					if (!objectId.HasValue)
						return new ValidationResult();

					var engineeringObject = uow.GetObjectByKey<EngineeringObject>(objectId.Value);

					if (engineeringObject == null)
						return ValidationResults.Failure(
							nameof(IFunction.RepresentedByObjectId),
							"The engineering object does not exist.");

					if (engineeringObject.ProjectId != exixting.ProjectId)
						return ValidationResults.Failure(
							nameof(IFunction.RepresentedByObjectId),
							"The engineering object belongs to another project.");

					// Include the referenced object in concurrency checks.
					DependencyVersions.Touch(uow, new[] { engineeringObject });

					return new ValidationResult();
				});
			return (result.Value, result.Validation);
		}

		public (IFunction? Value, ValidationResult Validation) Move(IFunction function, Guid? parentId)
		{
			var result = _move.Execute(function, parentId);

			// TODO: Check this
			return (result.Value, result.Validation);
		}

		public (IFunction? Value, ValidationResult Validation) ChangePath(IFunction function, IReadOnlyList<string> targetLevels)=>
			_changeWriter.Apply(function, targetLevels);

		private static IReadOnlyList<IFunction> OrderByDesignation(IEnumerable<Function> functions)
		{
			return functions
				.OrderBy(
					entity => entity.Designation,
					StringComparer.OrdinalIgnoreCase)
				.Cast<IFunction>()
				.ToList()
				.AsReadOnly();
		}
		
		private static ValidationResult ValidateCreation(UnitOfWork uow, Function entity)
		{
			Function? parent = null;

			if(entity.ParentId.HasValue)
			{
				parent = uow.GetObjectByKey<Function>(entity.ParentId.Value);

				if(parent == null)
					return ValidationResults.Failure(
						nameof(IFunction.ParentId),
						"The parent function does not exist.");

				if(parent.ProjectId != entity.ProjectId)
					return ValidationResults.Failure(
						nameof(IFunction.ParentId),
						"The parent function belongs to another project.");

				entity.Depth = checked(parent.Depth + 1);
			}
			else
			{
				entity.Depth = 0;
			}

			var duplicate = new XPQuery<Function>(uow)
				.Any(item =>
				item.ProjectId == entity.ProjectId &&
				item.Designation == entity.Designation &&
				item.ParentId == entity.ParentId);

			if(duplicate)
				return ValidationResults.Failure(
					nameof(IFunction.Designation),
					"The designation is already used under this parent in the project.");

			if (parent != null)
				DependencyVersions.Touch(uow, new[] { parent });

			return new ValidationResult();
		}

		private static void CopyFunction(UnitOfWork uow, Function source, Function target)
		{
			target.Id = source.Id;
			target.ProjectId = source.ProjectId;
			target.Designation = source.Designation;
			target.ParentId = source.ParentId;
			target.Depth = source.Depth;
		}

		private static void CopyChanges(UnitOfWork uow, Function source, Function target)
		{
			// Renaming a node does not alter its identity or structural relationships.
			target.Designation = source.Designation;
		}
	}
}
