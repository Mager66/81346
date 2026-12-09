using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.CAD.Library.CadEntity;
using ELPROCAD.DataAccess.Repositories.MDBX;

#if ARX_APP
using AcAp = Autodesk.AutoCAD.ApplicationServices;
using AcDb = Autodesk.AutoCAD.DatabaseServices;
#elif BRX_APP
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
#endif

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	/// <summary>
	/// Applies resolved symbol links to the drawing and reconciles stale MDBX links.
	/// </summary>
	internal sealed class CadPresentation
	{
		private readonly IMdbxRepository _mdbx;
		private readonly ExtractionProfile _extractionProfile;
		private readonly Terminals _terminals;
		private readonly CadSymbolLinkReconciler _symbolLinkReconciler;

		internal CadPresentation(IMdbxRepository mdbx, ExtractionProfile extractionProfile, Terminals terminals, CadSymbolLinkReconciler symbolLinkReconciler)
		{
			_mdbx = mdbx ?? throw new ArgumentNullException(nameof(mdbx));
			_extractionProfile = extractionProfile ?? throw new ArgumentNullException(nameof(extractionProfile));
			_terminals = terminals ?? throw new ArgumentNullException(nameof(terminals));
			_symbolLinkReconciler = symbolLinkReconciler ?? throw new ArgumentNullException(nameof(symbolLinkReconciler));
		}

		/// <summary>
		/// Saves terminal links and writes XData for successfully resolved symbols.
		/// </summary>
		internal int UpdateCadPresentations(AcAp.Document doc, ImportContext context, SheetAnalysisData analysis)
		{
			var processedBlocks = 0;
			var currentAspectPaths = context.AspectStores.ToDictionary(entry => entry.Key, entry => entry.Value.ReadPaths(context.ProjectId));

			// Release obsolete physical mappings on reference symbols first.
			foreach (var item in context.Items.OrderByDescending(x => x.IsReferenceContact))
			{
				if (context.MissingMasterBlocks.Contains(item.Block.ObjectId))
				{
					try
					{
						WriteMissingMasterMarker(doc, item);
						context.Fail(item.Block.ObjectId, "No master symbol matches the full aspect designation.");
					}
					catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
					{
						context.Fail(item.Block.ObjectId, exception.Message);
					}

					continue;
				}

				if (context.FailedBlocks.Contains(item.Block.ObjectId) || !context.ResolvedObjects.TryGetValue(item.Block.ObjectId, out var objectId))
					continue;

				try
				{
					VerifyResolvedAspects(doc, item, objectId, context, currentAspectPaths);

					_terminals.SaveSymbolTerminals(context, item, objectId, analysis);
					SaveInitialDesignationValues(context, item);

					// Replace inherited XData only when the resolved object has a different GUID.
					if (item.CopiedObjectId.HasValue && item.CopiedObjectId.Value != objectId)
					{
						EngineeringObjectLink.ReassignCopy(
							doc.Database,
							item.Block.ObjectId,
							item.CopiedObjectId.Value,
							objectId);
					}
					else
					{
						EngineeringObjectLink.Write(
							doc.Database,
							item.Block.ObjectId,
							objectId);
					}

					processedBlocks++;
				}
				catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
				{
					context.Fail(item.Block.ObjectId, exception.Message);
				}
			}

			return processedBlocks;
		}

		/// <summary>
		/// Reconciles persisted symbol links with the CAD objects on the analyzed sheet.
		/// </summary>
		internal int ReconcileSymbolLinks(AcAp.Document doc, ImportContext context)
		{
			var reconciliation = _symbolLinkReconciler.Reconcile(doc.Database,
				context.Document.Id, context.Sheet.Id);
			// Missing CAD objects have no usable ObjectId; their handles remain in the messages.
			foreach (var message in reconciliation.Errors)
				context.Errors.Add((AcDb.ObjectId.Null, message));
			return reconciliation.RemovedLinks;
		}

		/// <summary>
		/// Writes the missing-master marker to the configured reference text attribute.
		/// </summary>
		private void WriteMissingMasterMarker(AcAp.Document doc, ImportBlock item)
		{
			if (!_extractionProfile.AttributeMappings.TryGetValue("ReferenceText", out var tag))
				throw new InvalidOperationException("The profile has no ReferenceText mapping.");

			var captured = item.Block.GetAttribute(tag)
				?? throw new InvalidOperationException(
					$"No master symbol matches the full aspect designation. Attribute '{tag}' is missing.");

			using var transaction = doc.Database.TransactionManager.StartTransaction();

			if (transaction.GetObject(captured.ObjectId, AcDb.OpenMode.ForWrite) is not AcDb.AttributeReference attribute)			
				throw new InvalidOperationException($"Attribute '{tag}' is no longer available.");			

			attribute.TextString = "!";
			transaction.Commit();
		}

		/// <summary>
		/// Captures the raw designation values when a symbol is first registered.
		/// </summary>
		private void SaveInitialDesignationValues(ImportContext context, ImportBlock item)
		{
			if (item.RegisteredLink != null)
				return;

			var savedLink = _mdbx.CadSymbolLink.GetByBlock(
				context.Document.Id,
				item.Block.ObjectId.Handle.Value)
				?? throw new InvalidOperationException("The saved symbol link could not be found.");

			if (savedLink.DesignationValuesJson != null)
				return;

			var designationTags = new HashSet<string>(
				_extractionProfile.AspectRules
					.SelectMany(rule => rule.Sources)
					.Where(source => source.Scope == ExtractionSourceScope.Symbol)
					.Select(source => _extractionProfile.AttributeMappings[source.Role]),
				StringComparer.OrdinalIgnoreCase);

			// Contact references also capture their configured designation attribute.
			if (item.IsReferenceContact &&
				_extractionProfile.AttributeMappings.TryGetValue("ContactReferenceDesignation", out var tag))
			{
				designationTags.Add(tag);
			}

			var attributes = item.Block.Attributes
				?? throw new InvalidOperationException("Block attributes have not been loaded.");

			var rawValues = attributes
				.Where(attribute => designationTags.Contains(attribute.Tag))
				.ToDictionary(attribute => attribute.Tag, attribute => attribute.Value, StringComparer.OrdinalIgnoreCase);

			var validation = _mdbx.CadSymbolLink.SaveDesignationValues(savedLink, rawValues);

			if (!validation.IsValid)
			{
				throw new InvalidOperationException(string.Join(
					Environment.NewLine,
					validation.Errors.Select(error => error.ErrorMessage)));
			}
		}

		/// <summary>
		/// Verifies the stored aspect paths and checks that the symbol's CAD attributes
		/// still match the analysis snapshot before saving its link.
		/// </summary>
		private void VerifyResolvedAspects(AcAp.Document doc, ImportBlock item, Guid objectId, ImportContext context,
			IReadOnlyDictionary<ELPROCAD.CAD.Library.Analysis.Extraction.AspectKind, IReadOnlyDictionary<Guid, string[]>> currentAspectPaths)
		{
			var entity = _mdbx.EngineeringObject.GetById(objectId)
				?? throw new InvalidOperationException("The resolved engineering object no longer exists.");

			if (entity.ProjectId != context.ProjectId || entity.IsMarkedForDeletion)
				throw new InvalidOperationException("The resolved engineering object is no longer active in this project.");

			foreach (var aspect in item.Aspects)
			{
				// An empty member aspect does not request a change to the master.
				if (item.IsMember && aspect.Levels.Count == 0)
					continue;

				// An unchanged linked member can follow a path change made by its master.
				if (item.IsMember &&
					item.LinkedObjectId == objectId &&
					item.OriginalAspectPaths.TryGetValue(aspect.Kind, out var originalPath) &&
					Aspects.AspectPathHandler.SamePath(aspect.Levels, originalPath))
				{
					continue;
				}

				if (!context.AspectStores.TryGetValue(aspect.Kind, out var store))
					throw new InvalidOperationException($"Aspect '{aspect.Kind}' has no registered store.");

				var paths = currentAspectPaths[aspect.Kind];
				var expectedPath = Aspects.AspectPathHandler.RebaseAspectPath(
					aspect.Levels.ToArray(),
					context.OriginalAspectPaths[aspect.Kind],
					paths);

				var assignedPath = Aspects.AspectStore.ReadAssignedAspectPath(entity, store, paths);

				if (!Aspects.AspectPathHandler.SamePath(expectedPath, assignedPath))
				{
					throw new InvalidOperationException(
						$"The stored {aspect.Kind} path differs from the extracted symbol designation. Analyze again.");
				}
			}

			// Verify the live symbol before persisting its link and XData.
			var snapshot = new Aspects.AspectAttributeSnapshot(_extractionProfile);
			using var transaction = doc.Database.TransactionManager.StartOpenCloseTransaction();

			if (!snapshot.MatchesCapturedAspectAttributes(transaction, item))
				throw new InvalidOperationException("The symbol's aspect attributes changed during analysis. Analyze again.");
		}
	}
}
