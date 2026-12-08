using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;

namespace ELPROCAD.DataAccess.Changes.Functions
{
	/// <summary>
	/// Classifies a designation change without modifying persistent data.
	/// The target path must already be parsed into individual levels.
	/// </summary>
	internal class FunctionChangePlanner
	{
		internal FunctionChangePlan Plan(IFunction source, IReadOnlyList<string> targetLevels, IEnumerable<IFunction> projectFunctions)
		{
			if (source == null)
				throw new ArgumentNullException(nameof(source));

			if (targetLevels == null)
				throw new ArgumentNullException(nameof(targetLevels));

			if (projectFunctions == null)
				throw new ArgumentNullException(nameof(projectFunctions));

			if (targetLevels.Count == 0 || targetLevels.Any(level => string.IsNullOrWhiteSpace(level)))
				throw new ArgumentException("The target path must contain non-empty designation levels.", nameof(targetLevels));

			var functions = projectFunctions
				.Where(function => function.ProjectId == source.ProjectId)
				.ToDictionary(function => function.Id);

			var currentLevels = GetCurrentPath(source, functions);
			var target = targetLevels.ToArray();

			var parentChanged = !currentLevels
				.Take(currentLevels.Count - 1)
				.SequenceEqual(
				target.Take(target.Length - 1),
				StringComparer.OrdinalIgnoreCase);

			var designationChanged = !string.Equals(
				source.Designation,
				target[target.Length-1],
				StringComparison.OrdinalIgnoreCase);

			var kind = parentChanged
				? designationChanged
					? FunctionChangeKind.MoveAndRename
					: FunctionChangeKind.Move
				: designationChanged
					? FunctionChangeKind.Rename
					: FunctionChangeKind.None;

			return new FunctionChangePlan(
				source.Id,
				source.LoadedVersion,
				kind,
				target);
		}

		private static IReadOnlyList<string>GetCurrentPath(IFunction source, IReadOnlyDictionary<Guid, IFunction> functions)
		{
			var levels = new List<string>();
			var visited = new HashSet<Guid>();
			var current = source;

			while(true)
			{
				if (!visited.Add(current.Id))
					throw new InvalidOperationException("The function hierarchy contains a cycle.");

				levels.Add(current.Designation);

				if(!current.ParentId.HasValue)
					break;

				if (!functions.TryGetValue(current.ParentId.Value, out var parent))
					throw new InvalidOperationException("The parent function could not be found in the project.");

				current = parent;
			}

			levels.Reverse();
			return levels.AsReadOnly();
		}
	}
}
