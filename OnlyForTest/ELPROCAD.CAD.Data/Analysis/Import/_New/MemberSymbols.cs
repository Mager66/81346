using ELPROCAD.CAD.Data.Analysis.Import.Aspects;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.DataAccess.Contracts.MDBX.Objects;
using ELPROCAD.DataAccess.Repositories.MDBX.Objects;

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	/// <summary>
	/// Links member symbols to existing engineering objects using their aspect paths.
	/// </summary>
	internal sealed class MemberSymbols
	{
		private readonly IEngineeringObjectRepository _engineeringObjects;

		internal MemberSymbols(IEngineeringObjectRepository engineeringObjects)
		{
			_engineeringObjects = engineeringObjects
				?? throw new ArgumentNullException(nameof(engineeringObjects));
		}

		/// <summary>
		/// Validates existing member links and matches unlinked members against known master objects.
		/// </summary>
		/// <param name="context">The current sheet import after main symbols have been resolved.</param>
		/// <param name="masterObjectIds">The engineering object IDs eligible for new member links.</param>
		internal void ResolveMemberSymbols(ImportContext context, IEnumerable<Guid> masterObjectIds)
		{
			var members = context.Items
				.Where(item => item.IsMember && !context.FailedBlocks.Contains(item.Block.ObjectId))
				.ToArray();

			if (members.Length == 0)
				return;

			var objects = _engineeringObjects.GetByProjectId(context.ProjectId)
				.Where(entity => !entity.IsMarkedForDeletion)
				.ToDictionary(entity => entity.Id);

			var masterIds = new HashSet<Guid>(masterObjectIds);
			var masters = objects.Values.Where(entity => masterIds.Contains(entity.Id)).ToArray();

			// Read the current paths after main symbols have updated their aspect memberships.
			var currentPaths = context.AspectStores.ToDictionary(
				entry => entry.Key,
				entry => entry.Value.ReadPaths(context.ProjectId));

			bool MatchesPath(IEngineeringObject entity, AspectKind kind, AspectStore store, IReadOnlyList<string> requestedPath)
			{
				var assignedPath = AspectStore.ReadAssignedAspectPath(entity, store, currentPaths[kind]);
				return AspectPathHandler.SamePath(requestedPath, assignedPath);
			}

			foreach (var member in members)
			{
				var blockId = member.Block.ObjectId;

				try
				{
					// Only populated aspects contribute to member matching.
					var requests = member.Aspects
						.Where(aspect => aspect.Levels.Count > 0)
						.Select(aspect =>
						{
							if (!context.AspectStores.TryGetValue(aspect.Kind, out var store))
								throw new InvalidOperationException($"Aspect '{aspect.Kind}' has no registered store.");

							var rebased = AspectPathHandler.RebaseAspectPath(
								aspect.Levels.ToArray(),
								context.OriginalAspectPaths[aspect.Kind],
								currentPaths[aspect.Kind]);

							return (Kind: aspect.Kind, Store: store, Requested: aspect.Levels, Rebased: rebased);
						})
						.ToArray();

					if (member.LinkedObjectId is Guid linkedId)
					{
						if (!objects.TryGetValue(linkedId, out var linked))
							throw new InvalidOperationException("The linked engineering object is no longer active in this project.");

						foreach (var request in requests)
						{
							// An unchanged member path can follow a change made by its master.
							if (member.OriginalAspectPaths.TryGetValue(request.Kind, out var original) &&
								AspectPathHandler.SamePath(request.Requested, original))
							{
								continue;
							}

							if (!MatchesPath(linked, request.Kind, request.Store, request.Rebased))
							{
								throw new InvalidOperationException(
									$"The member symbol's {request.Kind} path conflicts with its linked object.");
							}
						}

						context.ResolvedObjects[blockId] = linkedId;
						continue;
					}

					if (requests.Length == 0)
						throw new InvalidOperationException("The member symbol has no aspect path for object matching.");

					// Match the complete path of every populated aspect against the same master.
					var matches = masters.Where(candidate => requests.All(request =>
						MatchesPath(candidate, request.Kind, request.Store, request.Rebased)))
						.ToArray();

					if (matches.Length == 0)
					{
						// Let the CAD presentation step display the missing-master marker.
						context.MissingMasterBlocks.Add(blockId);
						continue;
					}

					if (matches.Length > 1)
						throw new InvalidOperationException("The member symbol matches more than one master object.");

					context.ResolvedObjects[blockId] = matches[0].Id;
				}
				catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
				{
					context.Fail(blockId, exception.Message);
				}
			}
		}
	}
}
