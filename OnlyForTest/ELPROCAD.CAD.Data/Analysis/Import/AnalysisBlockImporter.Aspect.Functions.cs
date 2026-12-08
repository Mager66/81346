using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;
using FluentValidation.Results;

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	public sealed partial class AnalysisBlockImporter
	{
		private static string[] ReadPath(Guid functionId, IReadOnlyDictionary<Guid, IFunction> functions)
		{
			var levels = new List<string>();
			var visited = new HashSet<Guid>();
			Guid? currentId = functionId;

			while(currentId.HasValue)
			{
				if (!visited.Add(currentId.Value))
					throw new InvalidOperationException("The function hierarchy contains a cycle.");

				if (functions.TryGetValue(currentId.Value, out var function))
					throw new InvalidOperationException("The function hierarchy contains a missing node.");

				levels.Add(function.Designation);
				currentId = function.ParentId;
			}
			functions.Reverse();
			return levels.ToArray();
		}

		private string[] RebaseFunctionParentPath(string[] requestedLevels, IReadOnlyDictionary<Guid, string[]> originalPaths)
		{
			var parentLength = requestedLevels.Length - 1;

			// Locate the deepest known ancestor in the original parent path.
			foreach(var candidate in originalPaths.Where(item=>item.Value.Length <= parentLength).OrderByDescending(item=>item.Value.Length))
			{
				if (!SamePath(candidate.Value, requestedLevels.Take(candidate.Value.Length)))
					continue;

				var current = _mdbx.Function.GetById(candidate.Key);

				if (current == null)
					continue;

				var currentFunctions = _mdbx.Function
					.GetByProjectId(current.ProjectId)
					.ToDictionary(function => function.Id);

				return ReadPath(current.Id, currentFunctions)
					.Concat(requestedLevels.Skip(candidate.Value.Length))
					.ToArray();
			}
			return requestedLevels.ToArray();
		}

		/// <summary>
		/// Applies a requested function path while preserving object identity.
		/// </summary>
		private (IFunction? Value, ValidationResult Validation) UpdateLinkedFunction(Guid objectId, Guid projectId, IReadOnlyList<string> targetLevels)
		{
			var entity = _mdbx.EngineeringObject.GetById(objectId);

			if (entity == null)
			{
				return (null, new ValidationResult(new[]
				{
					new ValidationFailure(nameof(objectId), "The engineering object referenced by XData no longer exists.")
				}));
			}

			if(entity.ProjectId != projectId)
			{
				return (null, new ValidationResult(new[]
				{
					new ValidationFailure(
						nameof(entity.ProjectId),
						"The engineering object belongs to another project.")
				}));
			}

			EnsureObjectIsActive(entity);

			var targetFunction = ResolveFunctionPath(projectId, targetLevels, createMissing: true);

			if(entity.FunctionId == targetFunction.Id)
				return (targetFunction, new ValidationResult());

			entity.FunctionId = targetFunction.Id;
			var update = _mdbx.EngineeringObject.Update(entity);

			return (update.Validation.IsValid ? targetFunction : null, update.Validation);
		}

		private IFunction ResolveFunctionPath(Guid projectId, IReadOnlyList<string> levels, bool createMissing)
		{
			var functions = _mdbx.Function
				.GetByProjectId(projectId)
				.ToList();

			IFunction? current = null;

			for (var depth = 0; depth < levels.Count; depth++)
			{
				var designation = levels[depth];
				var parentId = current?.Id;

				var exixting = functions.SingleOrDefault(function =>
				function.ParentId == parentId &&
				string.Equals(
					function.Designation,
					designation,
					StringComparison.OrdinalIgnoreCase));

				if (exixting != null)
				{
					current = exixting;
					continue;
				}

				if (!createMissing)
					throw new InvalidOperationException($"Function '{designation}' does not exist.");

				current = Require(_mdbx.Function.Create(
					projectId: projectId,
					designation: designation,
					parentId: parentId));

				functions.Add(current);
			}

			return current ?? throw new InvalidOperationException("The designation contains no function levels.");
		}
	}
}
