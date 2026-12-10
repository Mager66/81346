using ELPROCAD.CAD.Data.Analysis.Base;
using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;

namespace ELPROCAD.CAD.Data.Analysis.Import.Aspects
{

	internal static class AspectPathHandler
	{
		/// <summary>
		/// Reads an aspect path from the root to the requested node.
		/// </summary>
		internal static string[] ReadPath<T>(Guid entityId, IReadOnlyDictionary<Guid, T> entities) where T : IAspectNode
		{
			var levels = new List<string>();
			var visited = new HashSet<Guid>();
			Guid? currentId = entityId;

			while (currentId.HasValue)
			{
				var id = currentId.Value;

				if (!visited.Add(currentId.Value))
					throw new InvalidOperationException($"The {typeof(T)} hierarchy contains a cycle at node '{id}'.");

				if (!entities.TryGetValue(currentId.Value, out var entity))
					throw new InvalidOperationException($"The {typeof(T)} hierarchy contains a missing node {id}.");

				levels.Add(entity.Designation);
				currentId = entity.ParentId;
			}

			// Parent traversal collects levels from leaf to root.
			levels.Reverse();
			return levels.ToArray();
		}

		/// <summary>
		/// Replaces the deepest known ancestor's original path with its current path.
		/// </summary>
		private static string[] RebaseFunctionParentPath(
			string[] requestedLevels, 
			IReadOnlyDictionary<Guid, string[]> originalPaths,
			IReadOnlyDictionary<Guid, string[]> currentPaths)
		{
			// Search only ancestors, starting with the longest matching prefix.
			foreach (var candidate in originalPaths
				.Where(entry => entry.Value.Length < requestedLevels.Length)
				.OrderByDescending(entry => entry.Value.Length))
			{
				var prefixLength = candidate.Value.Length;


				if (!SamePath(candidate.Value, requestedLevels.Take(prefixLength)))				
					continue;

				if (currentPaths.TryGetValue(candidate.Key, out var currentPath))				
					// Preserve the requested levels below the ancestor.
					return currentPath.Concat(requestedLevels.Skip(prefixLength)).ToArray();				
			}

			return requestedLevels.ToArray();
		}

		/// <summary>
		/// Compares path levels in order, ignoring case.
		/// </summary>
		internal static bool SamePath(IEnumerable<string> first, IEnumerable<string> second)
		{
			return first.SequenceEqual(second, StringComparer.OrdinalIgnoreCase);
		}


		/// <summary>
		/// Builds root-to-node paths from a snapshot of one aspect tree.
		/// </summary>
		internal static IReadOnlyDictionary<Guid, string[]> BuildAspectPaths(IEnumerable<(Guid Id, Guid? ParentId, string Designation)> nodes)
		{
			var byId = nodes.ToDictionary(node => node.Id);
			var paths = new Dictionary<Guid, string[]>();

			foreach (var node in byId.Values)
			{
				var levels = new Stack<string>();
				var visited = new HashSet<Guid>();

				for (Guid? id = node.Id; id.HasValue;)
				{
					if (!visited.Add(id.Value))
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
		internal static IReadOnlyList<string> RebaseAspectPath(IReadOnlyList<string> requested, IReadOnlyDictionary<Guid, string[]> originalPaths, IReadOnlyDictionary<Guid, string[]> currentPaths)
		{
			foreach (var ancestor in originalPaths.Where(pair => pair.Value.Length < requested.Count).OrderByDescending(pair => pair.Value.Length))
			{
				if (SamePath(ancestor.Value, requested.Take(ancestor.Value.Length)) &&
					currentPaths.TryGetValue(ancestor.Key, out var currentPath))
					return currentPath.Concat(requested.Skip(ancestor.Value.Length)).ToArray();
			}
			return requested;
		}

		/// <summary>
		/// Builds root-to-node paths from a snapshot of any aspect tree.
		/// </summary>
		internal static IReadOnlyDictionary<Guid, string[]> ReadPaths<TNode>(IEnumerable<TNode> nodes) where TNode : IAspectNode
		{
			return BuildAspectPaths(nodes.Select(node => (node.Id, node.ParentId, node.Designation)));
		}
	}
}
