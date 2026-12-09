using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.DataAccess.Contracts.MDBX.Objects;

namespace ELPROCAD.CAD.Data.Analysis.Import.Aspects
{
	/// <summary>
	/// Defines how the importer reads one aspect tree and assigns its nodes to engineering objects.
	/// </summary>
	internal sealed class AspectStore
	{
		/// <summary>
		/// Reads a project's aspect paths, indexed by node ID.
		/// </summary>
		internal Func<Guid, IReadOnlyDictionary<Guid, string[]>> ReadPaths { get; }

		/// <summary>
		/// Returns the object's assigned node ID, or null if the object has no node for this aspect.
		/// </summary>
		internal Func<IEngineeringObject, Guid?> GetNodeId { get; }

		/// <summary>
		/// Resolves a root-to-node path and creates any missing nodes.
		/// </summary>
		internal Func<Guid, IReadOnlyList<string>, Guid> ResolveOrCreateNodeId { get; }

		/// <summary>
		/// Sets the object's node assignment in memory. A null node ID clears the assignment.
		/// </summary>
		internal Action<IEngineeringObject, Guid?> AssignNodeId { get; }

		internal AspectStore(
				Func<Guid, IReadOnlyDictionary<Guid, string[]>> readPaths,
				Func<IEngineeringObject, Guid?> getNodeId,
				Func<Guid, IReadOnlyList<string>, Guid> resolveOrCreateNodeId,
				Action<IEngineeringObject, Guid?> assignNodeId)
		{
			ReadPaths = readPaths;
			GetNodeId = getNodeId;
			ResolveOrCreateNodeId = resolveOrCreateNodeId;
			AssignNodeId = assignNodeId;
		}

		/// <summary>
		/// Reads the path of the object's assigned node from the supplied snapshot.
		/// </summary>
		/// <returns>An empty path if the object has no node assigned for this aspect.</returns>
		/// <exception cref="InvalidOperationException">
		/// The object has an assigned node that is missing from the snapshot.
		/// </exception>
		internal static IReadOnlyList<string> ReadAssignedAspectPath(IEngineeringObject entity, AspectStore store, IReadOnlyDictionary<Guid, string[]> paths)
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
