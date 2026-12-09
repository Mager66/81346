using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;

namespace ELPROCAD.DataAccess.Changes.Products
{
	internal sealed class ProductChangePlanner
	{
		/// <summary>
		/// Classifies a designation change without modifying persistent data.
		/// The target path must already be parsed into individual levels.
		/// </summary>
		internal ProductChangePlan Plan(IProduct source, IReadOnlyList<string> targetLevels, IEnumerable<IProduct> projectProducts)
		{
			if (source == null)
				throw new ArgumentNullException(nameof(source));

			if (targetLevels == null)
				throw new ArgumentNullException(nameof(targetLevels));

			if (projectProducts == null)
				throw new ArgumentNullException(nameof(projectProducts));

			if (targetLevels.Count == 0 || targetLevels.Any(level => string.IsNullOrWhiteSpace(level)))
				throw new ArgumentException("The target path must contain non-empty designation levels.", nameof(targetLevels));

			var products = projectProducts
				.Where(product => product.ProjectId == source.ProjectId)
				.ToDictionary(product => product.Id);

			var currentLevels = GetCurrentPath(source, products);
			var target = targetLevels.ToArray();

			var parentChanged = !currentLevels
				.Take(currentLevels.Count - 1)
				.SequenceEqual(
					target.Take(target.Length - 1),
					StringComparer.OrdinalIgnoreCase);

			var designationChanged = !string.Equals(
				source.Designation,
				target[target.Length - 1],
				StringComparison.OrdinalIgnoreCase);

			var kind = parentChanged
				? designationChanged
					? EntityChangeKind.MoveAndRename
					: EntityChangeKind.Move
				: designationChanged
					? EntityChangeKind.Rename
					: EntityChangeKind.None;

			return new ProductChangePlan(
				source.Id,
				source.LoadedVersion,
				kind,
				target);
		}

		private static IReadOnlyList<string> GetCurrentPath(IProduct source, IReadOnlyDictionary<Guid, IProduct> products)
		{
			var levels = new List<string>();
			var visited = new HashSet<Guid>();
			var current = source;

			while (true)
			{
				if (!visited.Add(current.Id))
				{
					throw new InvalidOperationException(
						"The product hierarchy contains a cycle.");
				}

				levels.Add(current.Designation);

				if (!current.ParentId.HasValue)
					break;

				if (!products.TryGetValue(
					current.ParentId.Value,
					out var parent))
				{
					throw new InvalidOperationException(
						"The parent product could not be found in the project.");
				}
				current = parent;
			}

			levels.Reverse();
			return levels.AsReadOnly();
		}
	}
}
