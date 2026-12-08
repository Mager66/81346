using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;
using FluentValidation.Results;

#if ARX_APP
using AcAp = Autodesk.AutoCAD.ApplicationServices;
using AcDb = Autodesk.AutoCAD.DatabaseServices;
#elif BRX_APP
#endif

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	public sealed partial class AnalysisBlockImporter
	{
		private static string[] ReadPath(Guid locationId, IReadOnlyDictionary<Guid, ILocation> locations)
		{
			var levels = new List<string>();
			var visited = new HashSet<Guid>();
			Guid? currentId = locationId;

			while (currentId.HasValue)
			{
				if (!visited.Add(currentId.Value))
					throw new InvalidOperationException(
						"The location hierarchy contains a cycle.");

				if (!locations.TryGetValue(currentId.Value, out var location))
					throw new InvalidOperationException(
						"The location hierarchy contains a missing node.");

				levels.Add(location.Designation);
				currentId = location.ParentId;
			}

			levels.Reverse();
			return levels.ToArray();
		}

		private string[] RebaseLocationParentPath(string[] requestedLevels, IReadOnlyDictionary<Guid, string[]> originalPaths)
		{
			var parentLength = requestedLevels.Length - 1;

			// Locate the deepest known ancestor in the original parent path.
			foreach (var candidate in originalPaths
				.Where(item => item.Value.Length <= parentLength)
				.OrderByDescending(item => item.Value.Length))
			{
				if (!SamePath(
					candidate.Value,
					requestedLevels.Take(candidate.Value.Length)))
				{
					continue;
				}

				var current = _mdbx.Location.GetById(candidate.Key);

				if (current == null)
					continue;

				var currentLocations = _mdbx.Location
					.GetByProjectId(current.ProjectId)
					.ToDictionary(location => location.Id);

				return ReadPath(current.Id, currentLocations)
					.Concat(requestedLevels.Skip(candidate.Value.Length))
					.ToArray();
			}

			return requestedLevels.ToArray();
		}

		private ILocation ResolveLocationPath(Guid projectId, IReadOnlyList<string> levels, bool createMissing)
		{
			var locations = _mdbx.Location
				.GetByProjectId(projectId)
				.ToList();

			ILocation? current = null;

			for (var depth = 0; depth < levels.Count; depth++)
			{
				var designation = levels[depth];
				var parentId = current?.Id;

				var existing = locations.SingleOrDefault(location =>
					location.ParentId == parentId &&
					string.Equals(
						location.Designation,
						designation,
						StringComparison.OrdinalIgnoreCase));

				if (existing != null)
				{
					current = existing;
					continue;
				}

				if (!createMissing)
					throw new InvalidOperationException(
						$"Location '{designation}' does not exist.");

				current = Require(_mdbx.Location.Create(
					projectId,
					designation,
					parentId));

				locations.Add(current);
			}

			return current
				?? throw new InvalidOperationException(
					"The designation contains no location levels.");
		}

		/// <summary>
		/// Reassigns an existing object's aspect memberships in one object update.
		/// </summary>
		private void UpdateLinkedAspects(Guid objectId,	ImportContext context,
			IReadOnlyDictionary<AspectKind, IReadOnlyList<string>> targetPaths)
		{
			var entity = _mdbx.EngineeringObject.GetById(objectId)
				?? throw new InvalidOperationException("The linked engineering object no longer exists.");

			EnsureObjectIsActive(entity);

			if (entity.ProjectId != context.ProjectId)
				throw new InvalidOperationException("The engineering object belongs to another project.");

			var changed = false;

			foreach (var target in targetPaths)
			{
				if (!context.AspectStores.TryGetValue(target.Key, out var store))
					throw new InvalidOperationException($"Aspect '{target.Key}' has no registered store.");

				Guid? targetNodeId = target.Value.Count == 0
					? null
					: store.ResolveOrCreateNodeId(context.ProjectId, target.Value);

				if (store.GetNodeId(entity) == targetNodeId)
					continue;

				// Change the object's membership without moving the shared node.
				store.AssignNodeId(entity, targetNodeId);
				changed = true;
			}

			if (changed)
				Require(_mdbx.EngineeringObject.Update(entity));
		}
	}
}

