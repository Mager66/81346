using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.DataAccess.Repositories.MDBX;

namespace ELPROCAD.CAD.Data.Analysis.Import.Aspects
{
	/// <summary>
	/// Updates the aspect memberships of existing engineering objects.
	/// </summary>
	internal sealed class AspectMembershipUpdater
	{
		private readonly IMdbxRepository _mdbx;

		internal AspectMembershipUpdater(IMdbxRepository mdbx)
		{
			_mdbx = mdbx ?? throw new ArgumentNullException(nameof(mdbx));
		}

		/// <summary>
		/// Saves all changed memberships in one object update.
		/// An empty path clears the membership for that aspect.
		/// </summary>
		internal void UpdateLinkedAspects(
			Guid objectId,
			Guid projectId,
			IReadOnlyDictionary<AspectKind, AspectStore> aspectStores,
			IReadOnlyDictionary<AspectKind, IReadOnlyList<string>> targetPaths)
		{
			var entity = _mdbx.EngineeringObject.GetById(objectId)
				?? throw new InvalidOperationException("The linked engineering object no longer exists.");

			if (entity.ProjectId != projectId)
				throw new InvalidOperationException("The engineering object belongs to another project.");

			if (entity.IsMarkedForDeletion)
			{
				throw new InvalidOperationException(
					$"Engineering object '{entity.Id}' is marked for deletion. Restore it before editing.");
			}

			var changed = false;

			foreach (var target in targetPaths)
			{
				if (!aspectStores.TryGetValue(target.Key, out var store))
					throw new InvalidOperationException($"Aspect '{target.Key}' has no registered store.");

				Guid? targetNodeId = target.Value.Count == 0
					? null
					: store.ResolveOrCreateNodeId(projectId, target.Value);

				if (store.GetNodeId(entity) == targetNodeId)
					continue;

				// Reassign the object without moving the shared aspect node.
				store.AssignNodeId(entity, targetNodeId);
				changed = true;
			}

			if (!changed)
				return;

			var result = _mdbx.EngineeringObject.Update(entity);

			if (!result.Validation.IsValid)
			{
				throw new InvalidOperationException(string.Join(
					Environment.NewLine,
					result.Validation.Errors.Select(error => error.ErrorMessage).Distinct()));
			}

			if (result.Value == null)
				throw new InvalidOperationException("The update returned no engineering object.");
		}
	}
}
