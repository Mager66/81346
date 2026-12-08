using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.CAD.Library.CadEntity;
using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;
using ELPROCAD.DataAccess.Contracts.MDBX.Documents;
using ELPROCAD.DataAccess.Contracts.MDBX.Objects;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.DataAccess.Repositories.PDSX;
using FluentValidation.Results;

#if ARX_APP
using AcAp = Autodesk.AutoCAD.ApplicationServices;
using AcDb = Autodesk.AutoCAD.DatabaseServices;
#elif BRX_APP
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
#endif

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	public sealed partial class AnalysisBlockImporter
	{
		private static List<IGrouping<Guid, ImportBlock>> GroupLinkedMainSymbols(ImportContext context)
		{
			return context.Items
				.Where(item => !context.FailedBlocks.Contains(item.Block.ObjectId) &&
					!item.IsMember && item.LinkedObjectId.HasValue)
				.GroupBy(item => item.LinkedObjectId!.Value)
				.OrderBy(group => group.First().OriginalLevels.Length)
				.ThenBy(group => group.Key)
				.ToList();

		}

		private static void ValidateMainSymbolGroups(List<IGrouping<Guid, ImportBlock>> groups, ImportContext context)
		{
			// Reject different requested designations within one registered object group.
			foreach (var group in groups)
			{
				var first = group.First();

				var hasDifferentDesignations = group.Any(item =>
						!SamePath(
							item.RequestedLevels,
							first.RequestedLevels));

				if (!hasDifferentDesignations)
					continue;

				foreach (var item in group)
				{
					context.Fail(
						item.Block.ObjectId,
							"Main symbols share the same engineering object identifier " +
							"but have different designations. A copied symbol may require " +
							"a new engineering object. No change was applied to this group.");
				}

			}

			// Reject competing explicit requests at the same depth.
			var requests = groups
				.Where(group => !group.Any(item =>
					context.FailedBlocks.Contains(item.Block.ObjectId)))
				.Select(group => new
				{
					Group = group,
					Request = group.FirstOrDefault(item =>
						!SamePath(item.RequestedLevels, item.OriginalLevels))
				})
				.Where(item => item.Request != null)
				.ToList();

			// Compare requests within the same parent path.
			foreach (var parentGroup in requests.GroupBy(item => string.Join(
					LevelSeparator.ToString(),
					item.Request!.RequestedLevels.Take(item.Request.RequestedLevels.Length - 1)), StringComparer.OrdinalIgnoreCase))
			{
				foreach (var collision in parentGroup.GroupBy(
					item => item.Request!.RequestedLevels.Last(),
					StringComparer.OrdinalIgnoreCase)
					.Where(group => group.Count() > 1))
				{
					foreach (var request in collision)
					{
						foreach (var item in request.Group)
						{
							context.Fail(
								item.Block.ObjectId,
								"Different objects request the same designation under the same parent.");
						}
					}
				}
			}

		}


		private void ApplyLinkedMainSymbols(List<IGrouping<Guid, ImportBlock>> groups, ImportContext context)
		{
			// Pass 2: apply explicit changes, processing ancestors first.
			foreach (var group in groups)
			{
				if (group.Any(item => context.FailedBlocks.Contains(item.Block.ObjectId)))
					continue;

				try
				{
					var changed = group.FirstOrDefault(item => !SamePath(item.RequestedLevels, item.OriginalLevels));

					var changesByAspect = group
						.SelectMany(item => item.Aspects
						.Where(aspect => aspect.Levels.Count > 0 &&
						(!item.OriginalAspectPaths.TryGetValue(aspect.Kind, out var original) ||
						!SamePath(aspect.Levels, original))))
						.GroupBy(aspect => aspect.Kind);

					foreach (var changes in changesByAspect)
					{
						var kind = changes.Key;
						var requested = changes.First().Levels;

						if (changes.Any(aspect => !SamePath(aspect.Levels, requested)))
							throw new InvalidOperationException($"Main symbols request different {kind} paths for the same object.");

						var store = context.AspectStores[kind];
						var target = RebaseAspectPath(requested, originalPaths: context.OriginalAspectPaths[kind], currentPaths: store.ReadPaths(context.ProjectId));

						var validation = store.UpdateLinkedPath(group.Key, context.ProjectId, target);

						if (!validation.IsValid)
							throw new InvalidOperationException(string.Join(
								Environment.NewLine,
								validation.Errors.Select(error => error.ErrorMessage).Distinct()));
					}

					foreach (var item in group)
					{
						context.ResolvedObjects[item.Block.ObjectId] =
							item.LinkedObjectId!.Value;
					}
				}
				catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
				{
					foreach (var item in group)
						context.Fail(item.Block.ObjectId, exception.Message);
				}
			}

		}


		private void ImportUnlinkedMainSymbols(ImportContext context)
		{
			// Import previously unlinked main symbols after existing identities.
			foreach (var item in context.Items
				.Where(item => !item.IsMember && !item.LinkedObjectId.HasValue)
				.OrderBy(item => item.Aspects.Select(aspect => aspect.Levels.Count).DefaultIfEmpty(0).Min())
				.ThenBy(item => item.Block.ObjectId.Handle.Value))
			{
				if (context.FailedBlocks.Contains(item.Block.ObjectId))
					continue;
				try
				{
					var requestedPaths = new Dictionary<AspectKind, IReadOnlyList<string>>();

					foreach (var aspect in item.Aspects)
					{
						if (aspect.Levels.Count == 0)
							continue;

						if (!context.AspectStores.TryGetValue(aspect.Kind, out var store))
							throw new InvalidOperationException($"Aspect '{aspect.Kind}' has no registered store.");

						requestedPaths.Add(aspect.Kind, RebaseAspectPath(
							aspect.Levels,
							context.OriginalAspectPaths[aspect.Kind],
							store.ReadPaths(context.ProjectId)));
					}

					if (requestedPaths.Count == 0)
						throw new InvalidOperationException("The main symbol has no aspect path.");

					var entity = _mdbx.EngineeringObject.New(context.ProjectId);

					foreach (var request in requestedPaths)
					{
						var store = context.AspectStores[request.Key];
						var nodeId = store.ResolveOrCreateNodeId(context.ProjectId, request.Value);
						store.AssignNodeId(entity, nodeId);
					}

					var created = Require(_mdbx.EngineeringObject.Create(entity));
					context.ResolvedObjects[item.Block.ObjectId] = created.Id;
				}
				catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
				{
					context.Fail(item.Block.ObjectId, exception.Message);
				}
			}

		}
	}
}

