using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;
using ELPROCAD.DataAccess.Repositories.MDBX;
using FluentValidation.Results;

namespace ELPROCAD.CAD.Data.Analysis.Import.Aspects
{
	/// <summary>
	/// Resolves aspect paths from root to leaf and creates missing nodes when requested.
	/// </summary>
	internal sealed class AspectPathResolver
	{
		private readonly IMdbxRepository _mdbx;

		internal AspectPathResolver(IMdbxRepository mdbx)
		{
			_mdbx = mdbx ?? throw new ArgumentNullException(nameof(mdbx));
		}

		/// <summary>
		/// Returns the last node in the specified Location path.
		/// </summary>
		internal ILocation ResolveLocationPath(Guid projectId, IReadOnlyList<string> levels, bool createMissing)
		{
			return ResolvePath<ILocation>(
				levels,
				createMissing,
				() => _mdbx.Location.GetByProjectId(projectId),
				(designation, parentId) => _mdbx.Location.Create(projectId, designation, parentId));
		}

		/// <summary>
		/// Returns the last node in the specified Function path.
		/// </summary>
		internal IFunction ResolveFunctionPath(Guid projectId, IReadOnlyList<string> levels, bool createMissing)
		{
			return ResolvePath<IFunction>(
				levels,
				createMissing,
				() => _mdbx.Function.GetByProjectId(projectId),
				(designation, parentId) => _mdbx.Function.Create(projectId, designation, parentId));
		}

		/// <summary>
		/// Returns the last node in the specified Product path.
		/// </summary>
		internal IProduct ResolveProductPath(Guid projectId, IReadOnlyList<string> levels, bool createMissing)
		{
			return ResolvePath<IProduct>(
				levels,
				createMissing,
				() => _mdbx.Product.GetByProjectId(projectId),
				(designation, parentId) => _mdbx.Product.Create(projectId, designation, parentId));
		}

		/// <summary>
		/// Resolves an aspect path, creates any missing nodes, and returns the final node ID.
		/// </summary>
		internal static Guid ResolveOrCreateNodeId<TNode>(
			Guid projectId,
			IReadOnlyList<string> levels,
			Func<Guid, IEnumerable<TNode>> readNodes,
			Func<Guid, string, Guid?, (TNode? Value, ValidationResult Validation)> createNode)
			where TNode : class, IAspectNode
		{
			return ResolvePath<TNode>(
				levels,
				createMissing: true,
				readNodes: () => readNodes(projectId),
				createNode: (designation, parentId) => createNode(projectId, designation, parentId))
				.Id;
		}

		private static TNode ResolvePath<TNode>(
			IReadOnlyList<string> levels,
			bool createMissing,
			Func<IEnumerable<TNode>> readNodes,
			Func<string, Guid?, (TNode? Value, ValidationResult Validation)> createNode)
			where TNode : class, IAspectNode
		{
			if (levels == null)
				throw new ArgumentNullException(nameof(levels));

			if (levels.Count == 0)
				throw new ArgumentException("An aspect path must contain at least one level.", nameof(levels));

			var nodes = readNodes().ToLookup(node => node.ParentId);
			TNode? current = null;

			foreach (var designation in levels)
			{
				// A designation identifies a node only within its parent.
				var parentId = current?.Id;
				current = nodes[parentId].SingleOrDefault(node =>
					string.Equals(node.Designation, designation, StringComparison.OrdinalIgnoreCase));

				if (current != null)
					continue;

				if (!createMissing)
					throw new InvalidOperationException($"Aspect node '{designation}' does not exist in the requested path.");

				// Use the saved node as the parent of the next level.
				var result = createNode(designation, parentId);

				if (!result.Validation.IsValid)
				{
					throw new InvalidOperationException(string.Join(
						Environment.NewLine,
						result.Validation.Errors.Select(error => error.ErrorMessage).Distinct()));
				}

				current = result.Value
					?? throw new InvalidOperationException($"Creating aspect node '{designation}' returned no node.");
			}

			return current
				?? throw new InvalidOperationException("The aspect path did not resolve to a node.");
		}
	}
}
