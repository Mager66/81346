using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
		private void ResolveMemberSymbols(ImportContext context)
		{
			var members = context.Items
				.Where(item => item.IsMember &&
					!context.FailedBlocks.Contains(item.Block.ObjectId))
				.ToArray();

			if (members.Length == 0)
				return;

			// Main symbols have been applied. Read the current trees once for this pass.
			var currentPaths = context.AspectStores.ToDictionary(entry => entry.Key, entry => entry.Value.ReadPaths(context.ProjectId));

			var objects = _mdbx.EngineeringObject.GetByProjectId(context.ProjectId)
				.ToDictionary(entity => entity.Id);

			// Only objects resolved through a main symbol can be masters on this sheet.
			var masterObjectIds = new HashSet<Guid>();
			foreach(var main in context.Items.Where(item=>!item.IsMember))
			{
				if(!context.FailedBlocks.Contains(main.Block.ObjectId) && context.ResolvedObjects.TryGetValue(main.Block.ObjectId, out var masterId))
					masterObjectIds.Add(masterId);
			}


			foreach (var member in members)
			{
				try
				{
					var requests = member.Aspects
						.Where(aspect => aspect.Levels.Count > 0)
						.Select(aspect =>
						{
							if (!context.AspectStores.TryGetValue(aspect.Kind, out var store))
								throw new InvalidOperationException($"Aspect '{aspect.Kind}' has no registered store.");

							return (
								Kind: aspect.Kind,
								Store: store,
								Requested: aspect.Levels,
								Rebased: RebaseAspectPath(
									aspect.Levels,
									context.OriginalAspectPaths[aspect.Kind],
									currentPaths[aspect.Kind]));
						})
						.ToArray();

					IEngineeringObject entity;

					if(member.LinkedObjectId.HasValue && !member.IsPhysicalMember)
					{
						if (!objects.TryGetValue(member.LinkedObjectId.Value, out var linked))
							throw new InvalidOperationException("The linked object was not found in this project.");

						EnsureObjectIsActive(linked);
						entity = linked;

						foreach (var request in requests)
						{
							// An unchanged member follows a change made by its main symbol.
							if (member.OriginalAspectPaths.TryGetValue(request.Kind, out var original) &&
								SamePath(request.Requested, original))
								continue;

							var assigned = ReadAssignedAspectPath(entity, request.Store, currentPaths[request.Kind]);

							if (!SamePath(request.Rebased, assigned))
								throw new InvalidOperationException(
									$"The member symbol's {request.Kind} path conflicts with its linked object.");
						}
					}
					else
					{
						if (requests.Length == 0)
							throw new InvalidOperationException("The member symbol has no aspect path for object matching.");

						// Every supplied aspect must match the same active object.
						var matches = objects.Values
							.Where(candidate => !candidate.IsMarkedForDeletion)
							.Where(candidate => masterObjectIds.Contains(candidate.Id))
							.Where(candidate => requests.All(request => SamePath(
								request.Rebased,
								ReadAssignedAspectPath(
									candidate, request.Store, currentPaths[request.Kind]))))
							.ToArray();

						if (member.IsPhysicalMember && matches.Length == 0)
						{
							context.MissingMasterBlocks.Add(member.Block.ObjectId);
							continue;
						}

						if (matches.Length == 0)
							throw new InvalidOperationException("No existing object matches the member symbol's aspect paths.");

						if (matches.Length > 1)
							throw new InvalidOperationException("Multiple objects match the member symbol's aspect paths.");

						entity = matches[0];
					}

					context.ResolvedObjects[member.Block.ObjectId] = entity.Id;
				}
				catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
				{
					context.Fail(member.Block.ObjectId, exception.Message);
				}
			}
		}

		/// <summary>
		/// Resolves an existing object without creating or changing its aspect nodes.
		/// </summary>
		private IEngineeringObject ResolveMemberObject(ImportBlock item, ImportContext context)
		{
			if(item.LinkedObjectId.HasValue)
			{
				var entity = _mdbx.EngineeringObject.GetById(item.LinkedObjectId.Value)
					?? throw new InvalidOperationException("The linked engineering object no longer exists.");

				EnsureObjectIsActive(entity);

				if(entity.ProjectId != context.ProjectId)
					throw new InvalidOperationException("The linked object belongs to another project.");

				return entity;
			}

			var levels = RebaseLocationParentPath(item.RequestedLevels, context.OriginalPaths);
			var location = ResolveLocationPath(context.ProjectId, levels, createMissing: false);

			item.SourceLocationId = location.Id;
			return GetContainingObject(location.Id);
		}

		/// <summary>
		/// Verifies that a member symbol agrees with the resolved object.
		/// An unchanged member may follow a change made by the main symbol.
		/// </summary>
		private static void ValidateMemberAspect(AspectKind kind, IReadOnlyList<string> requested, IReadOnlyList<string> original, bool isLinked, Func<string[]> rebase, Func<string[]> readCurrentPath)
		{
			if (requested.Count == 0 || (isLinked && SamePath(requested, original)))
				return;

			if (!SamePath(rebase(), readCurrentPath()))
				throw new InvalidOperationException(
					$"The member symbol's {kind} designation conflicts with its linked object.");
		}
	}
}

