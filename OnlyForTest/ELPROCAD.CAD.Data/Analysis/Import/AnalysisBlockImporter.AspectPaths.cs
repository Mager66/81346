using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.DataAccess.Contracts.MDBX.Objects;
using FluentValidation.Results;

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	public sealed partial class AnalysisBlockImporter
	{
		private sealed class AspectStore
		{
			internal AspectStore(
				Func<Guid, IReadOnlyDictionary<Guid, string[]>> readPaths,
				Func<IEngineeringObject, Guid?> getNodeId,
				Func<Guid, IReadOnlyList<string>, Guid> resolveOrCreateNodeId,
				Action<IEngineeringObject, Guid> assignNodeId,
				Func<Guid, Guid, IReadOnlyList<string>, ValidationResult> updateLinkedPath)
			{
				ReadPaths = readPaths;
				GetNodeId = getNodeId;
				ResolveOrCreateNodeId = resolveOrCreateNodeId;
				AssignNodeId = assignNodeId;
				UpdateLinkedPath = updateLinkedPath;
			}

			internal Func<Guid, IReadOnlyDictionary<Guid, string[]>> ReadPaths { get; }
			internal Func<IEngineeringObject, Guid?> GetNodeId { get; }
			internal Func<Guid, IReadOnlyList<string>, Guid> ResolveOrCreateNodeId { get; }
			internal Action<IEngineeringObject, Guid> AssignNodeId { get; }
			internal Func<Guid, Guid, IReadOnlyList<string>, ValidationResult> UpdateLinkedPath { get; }
		}

		/// <summary>
		/// Registers how each aspect reads its tree and finds an object's assigned node.
		/// </summary>
		private Dictionary<AspectKind, AspectStore> CreateAspectStores() => new()
		{
			[AspectKind.Location] = new AspectStore(projectId => BuildAspectPaths(
				_mdbx.Location.GetByProjectId(projectId)
					.Select(node => (node.Id, node.ParentId, node.Designation))),
				entity => entity.LocationId,
				(projectId, levels) => ResolveLocationPath(projectId, levels.ToArray(), createMissing: true).Id,
				(entity, nodeId) => entity.LocationId = nodeId,
				(objectId, projectId, levels) => UpdateLinkedLocation(objectId, projectId, levels.ToArray()).Validation),

			[AspectKind.Function] = new AspectStore(
				projectId => BuildAspectPaths(
					_mdbx.Function.GetByProjectId(projectId)
						.Select(node => (node.Id, node.ParentId, node.Designation))),
				entity => entity.FunctionId,
				(projectId, levels) => ResolveFunctionPath(projectId, levels.ToArray(), createMissing: true).Id,
				(entity, nodeId) => entity.FunctionId = nodeId,
				(objectId, projectId, levels) => UpdateLinkedFunction(objectId, projectId, levels.ToArray()).Validation)
		};

		/// <summary>
		/// Builds root-to-node paths from a snapshot of one aspect tree.
		/// </summary>
		private static IReadOnlyDictionary<Guid, string[]> BuildAspectPaths(IEnumerable<(Guid Id, Guid? ParentId, string Designation)> nodes)
		{
			var byId = nodes.ToDictionary(node => node.Id);
			var paths = new Dictionary<Guid, string[]>();

			foreach (var node in byId.Values)
			{
				var levels = new Stack<string>();
				var visited = new HashSet<Guid>();

				for(Guid? id = node.Id; id.HasValue;)
				{
					if(!visited.Add(id.Value))
						throw new InvalidOperationException($"Aspect tree contains a cycle at node '{id}'.");

					if (!byId.TryGetValue(id.Value, out var current))
						throw new InvalidOperationException($"Aspect tree is missing node '{id}'.");

					levels.Push(current.Designation);
					id = current.ParentId;
				}
				paths.Add(node.Id, levels.ToArray());
			}
			return paths;
		}

		/// <summary>
		/// Follows a known ancestor to its current path and preserves the remaining levels.
		/// </summary>
		private static IReadOnlyList<string> RebaseAspectPath(IReadOnlyList<string> requested, IReadOnlyDictionary<Guid, string[]> originalPaths, IReadOnlyDictionary<Guid, string[]> currentPaths)
		{
			foreach(var ancestor in originalPaths.Where(pair=>pair.Value.Length < requested.Count).OrderByDescending(pair=>pair.Value.Length))
			{
				if (SamePath(ancestor.Value, requested.Take(ancestor.Value.Length)) &&
					currentPaths.TryGetValue(ancestor.Key, out var currentPath))
					return currentPath.Concat(requested.Skip(ancestor.Value.Length)).ToArray();
			}
			return requested;
		}

		private static IReadOnlyList<string> ReadAssignedAspectPath(IEngineeringObject entity, AspectStore store, IReadOnlyDictionary<Guid, string[]> paths)
		{
			var nodeId = store.GetNodeId(entity);

			if (!nodeId.HasValue)
				return Array.Empty<string>();

			return paths.TryGetValue(nodeId.Value, out var path)
				? path
				: throw new InvalidOperationException($"The aspect node '{nodeId}' assigned to object '{entity.Id}' could not be found.");
		}
	}
}
