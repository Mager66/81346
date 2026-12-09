using ELPROCAD.CAD.Data.Analysis.Import.Aspects;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ELPROCAD.CAD.Data.Analysis.Import.Entities
{
	/// <summary>
	/// Applies aspect changes requested by main symbols linked to existing objects.
	/// </summary>
	/// <remarks>
	/// ImportBlock and ImportContext are shared types used by the import steps.
	/// They must be accessible outside the former importer.
	/// </remarks>
	internal sealed class MainSymbols
	{
		private readonly AspectMembershipUpdater _locations;

		internal MainSymbols(AspectMembershipUpdater locations)
		{
			_locations = locations ?? throw new ArgumentNullException(nameof(locations));
		}

		/// <summary>
		/// Applies changes for each object group in the supplied order.
		/// </summary>
		internal void ApplyLinkedMainSymbols(IEnumerable<IGrouping<Guid, ImportBlock>> groups, ImportContext context)
		{
			foreach (var group in groups)
			{
				if (group.Any(item => context.FailedBlocks.Contains(item.Block.ObjectId)))
					continue;

				try
				{
					// An empty path clears a previously assigned aspect.
					var changesByAspect = group
						.SelectMany(item => item.Aspects.Where(aspect =>
							item.OriginalAspectPaths.TryGetValue(aspect.Kind, out var original)
								? !AspectPathHandler.SamePath(aspect.Levels, original)
								: aspect.Levels.Count > 0))
						.GroupBy(aspect => aspect.Kind);

					var targetPaths = new Dictionary<AspectKind, IReadOnlyList<string>>();

					foreach (var aspectChanges in changesByAspect)
					{
						var kind = aspectChanges.Key;
						var requested = aspectChanges.First().Levels;

						// All changes requested for this aspect must agree before saving.
						if (aspectChanges.Any(aspect => !AspectPathHandler.SamePath(aspect.Levels, requested)))
						{
							throw new InvalidOperationException(
								$"Main symbols request different {kind} paths for the same object.");
						}

						if (!context.AspectStores.TryGetValue(kind, out var store))
							throw new InvalidOperationException($"Aspect '{kind}' has no registered store.");

						targetPaths.Add(kind, AspectPathHandler.RebaseAspectPath(
							requested.ToArray(),
							context.OriginalAspectPaths[kind],
							store.ReadPaths(context.ProjectId)));
					}

					if (targetPaths.Count > 0)
					{
						_locations.UpdateLinkedAspects(
							group.Key,
							context.ProjectId,
							context.AspectStores,
							targetPaths);
					}

					// Publish the resolved links only after the object update succeeds.
					foreach (var item in group)
						context.ResolvedObjects[item.Block.ObjectId] = group.Key;
				}
				catch (Exception exception) when (
					exception is ArgumentException || exception is InvalidOperationException)
				{
					foreach (var item in group)
						context.Fail(item.Block.ObjectId, exception.Message);
				}
			}
		}

		/// <summary>
		/// Groups linked main symbols by engineering object ID.
		/// </summary>
		internal static List<IGrouping<Guid, ImportBlock>> GroupLinkedMainSymbols(ImportContext context)
		{
			return context.Items
				.Where(item =>
					!item.IsMember &&
					item.LinkedObjectId.HasValue &&
					!context.FailedBlocks.Contains(item.Block.ObjectId))
				.GroupBy(item => item.LinkedObjectId.GetValueOrDefault())
				// Use the shortest non-empty stored path across all aspects as the sort key.
				.OrderBy(group => group
					.SelectMany(item => item.OriginalAspectPaths.Values)
					.Where(path => path.Count > 0)
					.Select(path => path.Count)
					.DefaultIfEmpty(0)
					.Min())
				.ThenBy(group => group.Key)
				.ToList();
		}

		/// <summary>
		/// Validates that main symbols linked to the same engineering object agree
		/// on each aspect they supply.
		/// </summary>
		internal static void ValidateMainSymbolGroups(IEnumerable<IGrouping<Guid, ImportBlock>> groups, ImportContext context)
		{
			foreach (var group in groups)
			{
				if (group.Any(item => context.FailedBlocks.Contains(item.Block.ObjectId)))
					continue;

				// Different objects may share an aspect node. Check agreement within each object group.
				var aspectsByKind = group
					.SelectMany(item => item.Aspects)
					.GroupBy(aspect => aspect.Kind);

				foreach (var aspects in aspectsByKind)
				{
					// An evaluated empty path is a request to clear the aspect.
					var expected = aspects.First().Levels;

					if (aspects.All(aspect => AspectPathHandler.SamePath(expected, aspect.Levels)))
						continue;

					var message = $"Main symbols linked to object '{group.Key}' request different {aspects.Key} paths.";

					foreach (var item in group)
						context.Fail(item.Block.ObjectId, message);

					break;
				}
			}
		}

		/// <summary>
		/// Creates engineering objects for unlinked main symbols after linked objects
		/// have been updated.
		/// </summary>
		internal static void ImportUnlinkedMainSymbols(ImportContext context, ELPROCAD.DataAccess.Repositories.MDBX.Objects.IEngineeringObjectRepository engineeringObjects)
		{
			var mainSymbols = context.Items
				.Where(item => !item.IsMember && !item.LinkedObjectId.HasValue)
				.OrderBy(item => item.Aspects
					.Where(aspect => aspect.Levels.Count > 0)
					.Select(aspect => aspect.Levels.Count)
					.DefaultIfEmpty(0)
					.Min())
				.ThenBy(item => item.Block.ObjectId.Handle.Value);

			foreach (var item in mainSymbols)
			{
				var blockId = item.Block.ObjectId;

				if (context.FailedBlocks.Contains(blockId))
					continue;

				try
				{
					var paths = new Dictionary<AspectKind, (AspectStore Store, IReadOnlyList<string> Levels)>();

					foreach (var aspect in item.Aspects)
					{
						// An empty aspect has no node to assign to a new object.
						if (aspect.Levels.Count == 0)
							continue;

						if (!context.AspectStores.TryGetValue(aspect.Kind, out var store))
							throw new InvalidOperationException($"Aspect '{aspect.Kind}' has no registered store.");

						var levels = AspectPathHandler.RebaseAspectPath(
							aspect.Levels.ToArray(),
							context.OriginalAspectPaths[aspect.Kind],
							store.ReadPaths(context.ProjectId));

						paths.Add(aspect.Kind, (store, levels));
					}

					if (paths.Count == 0)
						throw new InvalidOperationException("The main symbol has no aspect path.");

					// Assign each resolved node before saving the object.
					var entity = engineeringObjects.New(context.ProjectId);

					foreach (var (store, levels) in paths.Values)
					{
						var nodeId = store.ResolveOrCreateNodeId(context.ProjectId, levels);
						store.AssignNodeId(entity, nodeId);
					}

					var result = engineeringObjects.Create(entity);
					if (!result.Validation.IsValid)
					{
						throw new InvalidOperationException(string.Join(
							Environment.NewLine,
							result.Validation.Errors.Select(error => error.ErrorMessage).Distinct()));
					}

					var created = result.Value
						?? throw new InvalidOperationException("Creating the engineering object returned no object.");

					context.ResolvedObjects[blockId] = created.Id;
				}
				catch (Exception exception) when (
					exception is ArgumentException || exception is InvalidOperationException)
				{
					context.Fail(blockId, exception.Message);
				}
			}
		}
	}
}
