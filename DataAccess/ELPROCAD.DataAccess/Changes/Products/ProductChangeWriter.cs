using DevExpress.Xpo;
using DevExpress.Xpo.DB.Exceptions;
using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;
using ELPROCAD.DataAccess.CRUD.Aspects;
using ELPROCAD.DataAccess.Database;
using ELPROCAD.DataAccess.Models.MDBX.Aspects;
using ELPROCAD.DataAccess.Models.MDBX.Objects;
using ELPROCAD.DataAccess.Validation;
using ELPROCAD.DataAccess.Validation.MDBX.Aspects;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Changes.Products
{
	internal sealed class ProductChangeWriter
	{
		private readonly IDatabaseAccess _database;
		private readonly Action? _afterStaging;
		private readonly ProductChangePlanner _planner = new();
		private readonly AspectNodeValidator _validator = new();

		internal ProductChangeWriter(IDatabaseAccess database, Action? afterStaging = null)
		{
			_database = database ?? throw new ArgumentNullException(nameof(database));
			_afterStaging = afterStaging;
		}

		internal (IProduct? Value, ValidationResult Validation) Apply(IProduct source, IReadOnlyList<string> targetLevels)
		{
			if (source == null)
				throw new ArgumentNullException(nameof(source));

			if (targetLevels == null)
				throw new ArgumentNullException(nameof(targetLevels));

			if (!source.LoadedVersion.HasValue)
				return (null, ValidationResults.Failure(nameof(source.LoadedVersion), "The original version is missing. Reload the location."));

			var target = targetLevels.ToArray();

			if (target.Length == 0 ||
				target.Any(level =>
					string.IsNullOrWhiteSpace(level) || level.Length > 255))
			{
				return (null, ValidationResults.Failure(
					nameof(targetLevels),
					"Each designation level must contain between 1 and 255 characters."));
			}

			try
			{
				return _database.ExecuteExplicit<
					(IProduct? Value, ValidationResult Validation)>(
					uow => Apply(uow, source, target));
			}
			catch (LockingException)
			{
				return (null, ValidationResults.Failure(
					string.Empty,
					"The product or related data changed during the operation. " +
					"No changes were saved. Reload the data."));
			}
			catch (Exception exception) when (VistaDbErrors.IsDuplicateKey(exception))
			{
				return (null, ValidationResults.Failure(
					nameof(source.Designation),
					"The requested change conflicts with an existing designation. " +
					"No changes were saved."));
			}
		}

		private (IProduct? Value, ValidationResult Validation) Apply(
			ExplicitUnitOfWork uow, IProduct source, string[] targetLevels)
		{
			var existing = uow.GetObjectByKey<Product>(source.Id);

			if (existing == null)
			{
				return (null, ValidationResults.Failure(
					nameof(source.Id),
					"The product no longer exists."));
			}

			if (existing.ProjectId != source.ProjectId ||
				Concurrency.GetVersion(uow, existing) != source.LoadedVersion)
			{
				return (null, ValidationResults.Failure(
					string.Empty,
					"The product has changed. Reload it before applying the change."));
			}

			var projectId = existing.ProjectId;

			var products = new XPQuery<Product>(uow)
				.Where(product => product.ProjectId == projectId)
				.ToList();

			// Rebuild the plan against the current database state.
			var plan = _planner.Plan(existing, targetLevels, products);

			if (plan.Kind == EntityChangeKind.None)
			{
				Concurrency.CaptureVersion(uow, existing);
				return (existing, new ValidationResult());
			}

			var subtree = MoveProduct.GetSubtree(existing, products);
			var subtreeIds = new HashSet<Guid>(
				subtree.Select(product => product.Id));

			var previousParent = existing.ParentId.HasValue
				? products.Single(product =>
					product.Id == existing.ParentId.Value)
				: null;

			var newParents = new List<Product>();
			Product? targetParent = null;

			// Resolve or prepare the target parent path without saving anything.
			for (var depth = 0; depth < plan.ParentLevels.Count; depth++)
			{
				var designation = plan.ParentLevels[depth];
				var parentId = targetParent?.Id;

				var candidate = products.SingleOrDefault(product =>
					product.ParentId == parentId &&
					string.Equals(
						product.Designation,
						designation,
						StringComparison.OrdinalIgnoreCase));

				if (candidate != null)
				{
					if (subtreeIds.Contains(candidate.Id))
					{
						return (null, ValidationResults.Failure(
							nameof(source.ParentId),
							"A product cannot be moved beneath itself or a descendant."));
					}

					targetParent = candidate;
					continue;
				}

				candidate = new Product
				{
					ProjectId = projectId,
					Designation = designation,
					ParentId = parentId,
					Depth = depth
				};

				var validation = _validator.Validate(candidate);

				if (!validation.IsValid)
					return (null, validation);

				newParents.Add(candidate);
				products.Add(candidate);
				targetParent = candidate;
			}

			var newDepth = plan.ParentLevels.Count;
			var depthDifference = checked(newDepth - existing.Depth);

			var originalDepths = subtree.ToDictionary(
				product => product.Id,
				product => product.Depth);

			var finalDepths = subtree.ToDictionary(
				product => product.Id,
				product => checked(product.Depth + depthDifference));

			if (originalDepths.Values.Any(depth => depth < 0) ||
				finalDepths.Values.Any(depth => depth < 0))
			{
				return (null, ValidationResults.Failure(
					string.Empty,
					"The product hierarchy contains invalid depths."));
			}

			// Validate the complete final structure, including prepared parents.
			var finalState = products.Select(product => new
			{
				// Validate sibling uniqueness using the final parent relationship.
				ParentId = product.Id == existing.Id
				? targetParent?.Id
				: product.ParentId,

				Designation = product.Id == existing.Id
					? plan.Designation
					: product.Designation
			});

			foreach (var siblings in finalState.GroupBy(product => product.ParentId))
			{
				var duplicate = siblings
					.GroupBy(
						product => product.Designation,
						StringComparer.OrdinalIgnoreCase)
					.FirstOrDefault(group => group.Count() > 1);

				if (duplicate != null)
				{
					return (null, ValidationResults.Failure(
						nameof(source.Designation),
						$"Designation '{duplicate.Key}' would occur more than once " +
						"under the same parent."));
				}
			}

			// Stage existing nodes outside the valid depth range.
			// This avoids intermediate unique-index collisions.
			foreach (var product in subtree)
			{
				product.Depth = checked(-originalDepths[product.Id] - 1);
				uow.Save(product);
			}

			uow.FlushChanges();

			// Test hook used to verify rollback after database writes.
			_afterStaging?.Invoke();

			foreach (var parent in newParents)
				uow.Save(parent);

			existing.ParentId = targetParent?.Id;
			existing.Designation = plan.Designation;

			foreach (var product in subtree)
			{
				product.Depth = finalDepths[product.Id];
				uow.Save(product);
			}

			if (previousParent?.Id != targetParent?.Id)
			{
				var changedParents = new List<Product>();

				if (previousParent != null)
					changedParents.Add(previousParent);

				if (targetParent != null)
					changedParents.Add(targetParent);

				DependencyVersions.Touch(uow, changedParents);

				RemoveUnusedAncestors(
					uow,
					previousParent,
					products);
			}

			uow.CommitTransaction();

			Concurrency.CaptureVersion(uow, existing);

			return (existing, new ValidationResult());
		}

		private static void RemoveUnusedAncestors(ExplicitUnitOfWork uow, Product? candidate, List<Product> products)
		{
			while (candidate != null)
			{
				var candidateId = candidate.Id;

				var hasChildren = products.Any(product => product.ParentId == candidateId);

				if (hasChildren || candidate.RepresentedByObjectId.HasValue)
					return;

				var hasObjects = new XPQuery<EngineeringObject>(uow)
					.Any(entity => entity.ProductId == candidateId);

				if (hasObjects)
					return;

				var parentId = candidate.ParentId;

				uow.Delete(candidate);
				products.Remove(candidate);

				candidate = parentId.HasValue
					? products.Single(product => product.Id == parentId.Value)
					: null;

				// Removing a child changes the parent's dependency version.
				if (candidate != null)
					DependencyVersions.Touch(uow, new[] { candidate });
			}
		}
	}
}
