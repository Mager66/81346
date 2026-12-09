using DevExpress.Xpo;
using ELPROCAD.DataAccess.Changes.Products;
using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;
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
	internal sealed class ProductRepository : IProductRepository
	{
		private readonly Read _read;
		private readonly Create _create;
		private readonly Update _update;
		private readonly Delete _delete;
		private readonly MoveProduct _move;
		private readonly AspectNodeValidator _validator = new();
		private readonly ProductChangeWriter _changeWriter;

		internal ProductRepository(Read read, Create create, Update update, Delete delete, MoveProduct move, ProductChangeWriter changeWriter)
		{
			_read = read ?? throw new ArgumentNullException(nameof(read));
			_create = create ?? throw new ArgumentNullException(nameof(create));
			_update = update ?? throw new ArgumentNullException(nameof(update));
			_delete = delete ?? throw new ArgumentNullException(nameof(delete));
			_move = move ?? throw new ArgumentNullException(nameof(move));
			_changeWriter = changeWriter ?? throw new ArgumentNullException(nameof(changeWriter));
		}

		public IProduct? GetById(Guid id) => _read.GetById<Product>(id);

		public IReadOnlyList<IProduct> GetRoots(Guid projectId)
		{
			return OrderByDesignation(
				_read.GetAll<Product>(
					entity => entity.ProjectId == projectId
						&& entity.ParentId == null));
		}		

		public IReadOnlyList<IProduct> GetChildren(Guid parentId)
		{
			return OrderByDesignation(
				_read.GetAll<Product>(
					entity => entity.ParentId == parentId));
		}

		public IReadOnlyList<IProduct> GetByProjectId(Guid projectId)
		{
			return _read.GetAll<Product>(
					entity => entity.ProjectId == projectId)
				.OrderBy(entity => entity.Depth)
				.ThenBy(
					entity => entity.Designation,
					StringComparer.OrdinalIgnoreCase)
				.Cast<IProduct>()
				.ToList()
				.AsReadOnly();
		}

		public (IProduct? Value, ValidationResult Validation) Create(Guid projectId, string designation, Guid? parentId = null)
		{
			var input = new Product
			{
				ProjectId = projectId,
				Designation = designation,
				ParentId = parentId
			};

			var result = _create.New(
				input,
				entity => _validator.Validate(entity),
				CopyProduct,
				ValidateCreation);

			return (result.Value, result.Validation);
		}

		public (IProduct? Value, ValidationResult Validation) Update(IProduct entity)
		{
			if (entity == null)
				throw new ArgumentNullException(nameof(entity));

			var input = new Product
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
				item => _validator.Validate(item),
				CopyChanges,
				(uow, existing) =>
				{
					if (input.ProjectId != existing.ProjectId)
					{
						return ValidationResults.Failure(
							nameof(IProduct.ProjectId),
							"Changing the project is not supported by this operation.");
					}

					if (input.ParentId != existing.ParentId || input.Depth != existing.Depth)
					{
						return ValidationResults.Failure(
							nameof(IProduct.ParentId),
							"Changing the node's position is not supported by this operation.");
					}

					if (input.RepresentedByObjectId != existing.RepresentedByObjectId)
					{
						return ValidationResults.Failure(
							nameof(IProduct.RepresentedByObjectId),
							"Changing the representing object is not supported by this operation.");
					}

					var duplicate = new XPQuery<Product>(uow)
					.Any(item =>
						item.ProjectId == existing.ProjectId &&
						item.ParentId == existing.ParentId &&
						item.Designation == input.Designation &&
						item.Id != existing.Id);

					return duplicate
					? ValidationResults.Failure(
						nameof(IProduct.Designation),
						"The designation is already used under this parent in the project.")
					: new ValidationResult();
				});

			return (result.Value, result.Validation);
		}

		public ValidationResult Delete(IProduct entity)
		{
			if (entity == null)
				throw new ArgumentNullException(nameof(entity));

			return _delete.Remove<Product>(
				entity.Id,
				entity.LoadedVersion,
				validateDatabase: (uow, existing) =>
				{
					var hasChildren = new XPQuery<Product>(uow)
						.Any(item => item.ParentId == existing.Id);

					if (hasChildren)
					{
						return ValidationResults.Failure(
							string.Empty,
							"The product cannot be deleted while it contains child products.");
					}

					var hasObjects = new XPQuery<EngineeringObject>(uow)
						.Any(item => item.ProductId == existing.Id);

					if (hasObjects)
					{
						return ValidationResults.Failure(
							string.Empty,
							"The product cannot be deleted while engineering objects belong to it.");
					}

					if (existing.RepresentedByObjectId.HasValue)
					{
						return ValidationResults.Failure(
							nameof(IProduct.RepresentedByObjectId),
							"The product cannot be deleted while it is represented by an engineering object.");
					}

					return new ValidationResult();
				});
		}

		public (IProduct? Value, ValidationResult Validation) SetRepresentingObject(IProduct product, Guid? objectId)
		{
			if (product == null)
				throw new ArgumentNullException(nameof(product));

			if (objectId.HasValue && objectId.Value == Guid.Empty)
			{
				return (null, ValidationResults.Failure(
					nameof(IProduct.RepresentedByObjectId),
					"The representing object identifier must not be an empty GUID."));
			}

			var input = new Product
			{
				Id = product.Id,
				LoadedVersion = product.LoadedVersion
			};

			var result = _update.Save(input,
				// This operation changes only the representing-object reference.
				_ => new ValidationResult(),
				(uow, source, target) =>
				{
					target.RepresentedByObjectId = objectId;
				},
				(uow, existing) =>
				{
					if (!objectId.HasValue)
						return new ValidationResult();

					var engineeringObject =
						uow.GetObjectByKey<EngineeringObject>(objectId.Value);

					if (engineeringObject == null)
					{
						return ValidationResults.Failure(
							nameof(IProduct.RepresentedByObjectId),
							"The engineering object does not exist.");
					}

					if (engineeringObject.ProjectId != existing.ProjectId)
					{
						return ValidationResults.Failure(
							nameof(IProduct.RepresentedByObjectId),
							"The engineering object belongs to another project.");
					}

					// Include the referenced object in concurrency checks.
					DependencyVersions.Touch(uow, new[] { engineeringObject });

					return new ValidationResult();
				});

			return (result.Value, result.Validation);
		}

		public (IProduct? Value, ValidationResult Validation) Move(IProduct product, Guid? parentId)
		{
			var result = _move.Execute(product, parentId);

			return (result.Value, result.Validation);
		}

		public (IProduct? Value, ValidationResult Validation) ChangePath(IProduct product, IReadOnlyList<string> targetLevels) => _changeWriter.Apply(product, targetLevels);


		private static ValidationResult ValidateCreation(UnitOfWork uow, Product entity)
		{
			Product? parent = null;

			if (entity.ParentId.HasValue)
			{
				parent = uow.GetObjectByKey<Product>(
					entity.ParentId.Value);

				if (parent == null)
				{
					return ValidationResults.Failure(
						nameof(IProduct.ParentId),
						"The parent product does not exist.");
				}

				if (parent.ProjectId != entity.ProjectId)
				{
					return ValidationResults.Failure(
						nameof(IProduct.ParentId),
						"The parent product belongs to another project.");
				}

				entity.Depth = checked(parent.Depth + 1);
			}
			else
			{
				entity.Depth = 0;
			}

			var duplicate = new XPQuery<Product>(uow)
				.Any(item =>
					item.ProjectId == entity.ProjectId &&
					item.ParentId == entity.ParentId &&
					item.Designation == entity.Designation);

			if (duplicate)
			{
				return ValidationResults.Failure(
					nameof(IProduct.Designation),
					"The designation is already used under this parent in the project.");
			}

			if (parent != null)
			{
				// Commit the parent dependency version together with the new child.
				DependencyVersions.Touch(uow, new[] { parent });
			}

			return new ValidationResult();
		}

		private static IReadOnlyList<IProduct> OrderByDesignation(IEnumerable<Product> products)
		{
			return products
				.OrderBy(
					entity => entity.Designation,
					StringComparer.OrdinalIgnoreCase)
				.Cast<IProduct>()
				.ToList()
				.AsReadOnly();
		}

		private static void CopyProduct(UnitOfWork uow, Product source, Product target)
		{
			target.Id = source.Id;
			target.ProjectId = source.ProjectId;
			target.Designation = source.Designation;
			target.ParentId = source.ParentId;
			target.Depth = source.Depth;
		}

		private static void CopyChanges(UnitOfWork uow, Product source, Product target)
		{
			// Renaming a node does not alter its identity or structural relationships.
			target.Designation = source.Designation;
		}
	}
}
