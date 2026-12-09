namespace ELPROCAD.DataAccess.Changes.Products
{
	/// <summary>
	/// Describes the requested change to an existing product node.
	/// </summary>
	internal sealed class ProductChangePlan
	{

		public Guid ProductId { get; }

		public int? LoadedVersion { get; }

		public EntityChangeKind Kind { get; }

		public string Designation { get; }

		/// <summary>
		/// Gets the desired parent path.
		/// An empty collection means the root level.
		/// </summary>
		public IReadOnlyList<string> ParentLevels { get; }

		internal ProductChangePlan(Guid productId, int? loadedVersion, EntityChangeKind kind, IEnumerable<string> targetLevels)
		{
			ProductId = productId;
			LoadedVersion = loadedVersion;
			Kind = kind;

			var levels = targetLevels.ToArray();

			Designation = levels[levels.Length - 1];
			ParentLevels = Array.AsReadOnly(
				levels.Take(levels.Length - 1).ToArray());
		}
	}
}
