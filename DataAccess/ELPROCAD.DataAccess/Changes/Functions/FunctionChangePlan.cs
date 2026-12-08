namespace ELPROCAD.DataAccess.Changes.Functions
{
	/// <summary>
	/// Describes the requested change to an existing function node.
	/// </summary>
	internal sealed class FunctionChangePlan
	{
		public Guid FunctionId { get; }

		public int? LoadedVersion { get; }

		public FunctionChangeKind Kind { get; }

		public string Designation {  get; }

		/// <summary>
		/// Gets the desired parent path.
		/// An empty collection means the root level.
		/// </summary>
		public IReadOnlyList<string> ParentLevels { get; }

		internal FunctionChangePlan(Guid functionId, int? loadedVersion, FunctionChangeKind kind, IEnumerable<string> targetLevels)
		{
			FunctionId = functionId;
			LoadedVersion = loadedVersion;
			Kind = kind;

			var levels = targetLevels.ToArray();
			Designation = levels[levels.Length - 1];
			ParentLevels = Array.AsReadOnly(levels.Take(levels.Length - 1).ToArray());
		}
	}
}
