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

namespace ELPROCAD.DataAccess.Changes.Functions
{
	internal sealed class FunctionChangeWriter
	{
		private readonly IDatabaseAccess _database;
		private readonly Action? _afterStaging;
		private readonly FunctionChangePlanner _planner = new();
		private readonly AspectNodeValidator _validator = new();

		internal FunctionChangeWriter(IDatabaseAccess database, Action? afterStaging = null)
		{
			_database = database ?? throw new ArgumentNullException(nameof(database));
			_afterStaging = afterStaging;
		}

		internal(IFunction? Value, ValidationResult Validation) Apply
			(IFunction source, IReadOnlyList<string> targetLevels)
		{
			if (source == null)
				throw new ArgumentNullException(nameof(source));

			if (targetLevels == null)
				throw new ArgumentNullException(nameof(targetLevels));

			if (!source.LoadedVersion.HasValue)
				return (null, ValidationResults.Failure(nameof(source.LoadedVersion), 
					"The original version is missing. Reload the function."));

			var target = targetLevels.ToArray();

			if(target.Length == 0 || target.Any(level=>string.IsNullOrWhiteSpace(level) || level.Length > 255))
				return (null, ValidationResults.Failure(
					nameof(targetLevels),
					"Each designation level must contain between 1 and 255 characters."));

			try
			{
				return _database.ExecuteExplicit<(IFunction? Value, ValidationResult Validation)>(
					uow => Apply(uow, source, target));
			}
			catch (LockingException)
			{
				return (null, ValidationResults.Failure(
					string.Empty,
					"The function or related data changed during the operation. " +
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
		

		private (IFunction? Value, ValidationResult Validation) Apply(
			ExplicitUnitOfWork uow, IFunction source, string[] targetLevels)
		{
			var existing = uow.GetObjectByKey<Function>(source.Id);
			if (existing == null)
				return (null, ValidationResults.Failure(
					nameof(source.Id), "The function no longer exists."));

			if (existing.ProjectId != source.ProjectId ||
				Concurrency.GetVersion(uow, existing) != source.LoadedVersion)
				return (null, ValidationResults.Failure(
					string.Empty, "The function has changed. Reload it before applying the change."));

			var projectId = existing.ProjectId;

			var functions = new XPQuery<Function>(uow)
				.Where(function => function.ProjectId == projectId)
				.ToList();

			// Rebuild the plan against the current database state.
			var plan = _planner.Plan(existing, targetLevels, functions);

			if(plan.Kind == FunctionChangeKind.None)
			{
				Concurrency.CaptureVersion(uow, existing);
				return (existing, new ValidationResult());
			}

			var subtree = MoveFunction.GetSubtree(existing, functions);
			var subtreeIds = new HashSet<Guid>(subtree.Select(function => function.Id));

			var previousParent = existing.ParentId.HasValue
				? functions.Single(function=>function.Id == existing.ParentId.Value) 
				: null;

			var newParents = new List<Function>();
			Function? targetParent = null;

			// Resolve or prepare the target parent path without saving anything.
			for(var depth = 0; depth < plan.ParentLevels.Count; depth++)
			{
				var designation = plan.ParentLevels[depth];
				var parentId = targetParent?.Id;

				var candidate = functions.SingleOrDefault(function =>
					function.ParentId == parentId &&
					string.Equals(
						function.Designation,
						designation,
						StringComparison.OrdinalIgnoreCase));

				if(candidate != null)
				{
					if(subtreeIds.Contains(candidate.Id))
					{
						return (null, ValidationResults.Failure(
							nameof(source.ParentId),
							"A function cannot be moved beneath itself or a descendant."));
					}
					targetParent = candidate;
					continue;
				}

				candidate = new Function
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
				functions.Add(candidate);
				targetParent = candidate;
			}

			var newDepth = plan.ParentLevels.Count;
			var depthDifference = checked(newDepth - existing.Depth);

			var originalDepths = subtree.ToDictionary(
				function => function.Id,
				function => function.Depth);

			var finalDepths = subtree.ToDictionary(
				function => function.Id,
				function => checked(function.Depth + depthDifference));

			if (originalDepths.Values.Any(depth => depth < 0) ||
				finalDepths.Values.Any(depth => depth < 0))
			{
				return (null, ValidationResults.Failure(
					string.Empty,
					"The function hierarchy contains invalid depths."));
			}

			// Validate the complete final structure, including prepared parents.
			var finalState = functions.Select(function => new
			{
				// Validate sibling uniqueness using the final parent relationship.
				ParentId = function.Id == existing.Id
				? targetParent?.Id
				: function.ParentId,

				Designation = function.Id == existing.Id
				? plan.Designation
				: function.Designation
			});

			foreach (var siblings in finalState.GroupBy(function => function.ParentId))
			{
				var duplicate = siblings
					.GroupBy(
						function => function.Designation,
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
			foreach(var function in functions)
			{
				function.Depth = checked(-originalDepths[function.Id] - 1);
				uow.Save(function);
			}
			
			uow.FlushChanges();
			
			// Test hook used to verify rollback after database writes.
			_afterStaging?.Invoke();

			foreach(var parent in newParents)
				uow.Save(parent);

			existing.ParentId = targetParent?.Id;
			existing.Designation = plan.Designation;

			foreach(var function in subtree)
			{
				function.Depth = finalDepths[function.Id];
				uow.Save(function);
			}

			if (previousParent?.Id != targetParent?.Id)
			{
				var changedParents = new List<Function>();

				if (previousParent != null)
					changedParents.Add(previousParent);

				if (targetParent != null)
					changedParents.Add(targetParent);

				DependencyVersions.Touch(uow, changedParents);

				RemoveUnusedAncestors(
					uow,
					previousParent,
					functions);
			}

			uow.CommitTransaction();

			Concurrency.CaptureVersion(uow, existing);

			return (existing, new ValidationResult());
		}

		private static void RemoveUnusedAncestors(ExplicitUnitOfWork uow, Function? candidate, List<Function> functions)
		{
			while (candidate != null)
			{
				var candidateId = candidate.Id;

				var hasChildren = functions.Any(function => function.ParentId == candidateId);

				if (hasChildren || candidate.RepresentedByObjectId.HasValue)
					return;

				var hasObjects = new XPQuery<EngineeringObject>(uow)
					.Any(entity => entity.FunctionId == candidateId);

				if (hasObjects)
					return;

				var parentId = candidate.ParentId;

				uow.Delete(candidate);
				functions.Remove(candidate);

				candidate = parentId.HasValue
					? functions.Single(function => function.Id == parentId.Value)
					: null;

				// Removing a child changes the parent's dependency version.
				if (candidate != null)
					DependencyVersions.Touch(uow, new[] { candidate });
			}
		}
	}
}
