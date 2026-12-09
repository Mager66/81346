using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Data.Analysis.Import.Aspects;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.CAD.Library.CadEntity;
using ELPROCAD.DataAccess.Contracts.MDBX.Objects;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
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
	/// Reads CAD symbols for sheet import, extracts their aspect paths,
	/// and records their initial links and terminal values.
	/// </summary>
	internal sealed class ImportBlockReader
	{
		private readonly IMdbxRepository _mdbx;
		private readonly ExtractionProfile _extractionProfile;
		private readonly IObjectExtractor _objektExtractor;

		internal ImportBlockReader(IMdbxRepository mdbx, ExtractionProfile extractionProfile, IObjectExtractor objektExtractor)
		{
			_mdbx = mdbx ?? throw new ArgumentNullException(nameof(mdbx));
			_extractionProfile = extractionProfile ?? throw new ArgumentNullException(nameof(extractionProfile));
			_objektExtractor = objektExtractor ?? throw new ArgumentException(nameof(objektExtractor));
		}

		/// <summary>
		/// Reads the eligible blocks on the sheet and records any failures per block.
		/// </summary>
		internal void ReadImportBlocks(AcAp.Document doc, SheetAnalysisData result,	ImportContext context)
		{
			// Use the configured symbol attributes from every aspect in the diagnostics.
			var designationTags = new HashSet<string>(
				_extractionProfile.AspectRules
					.SelectMany(rule => rule.Sources)
					.Where(source => source.Scope == ExtractionSourceScope.Symbol)
					.Select(source => _extractionProfile.AttributeMappings[source.Role]),
				StringComparer.OrdinalIgnoreCase);

			if (_extractionProfile.AttributeMappings.TryGetValue("ContactReferenceDesignation", out var referenceTag))
				designationTags.Add(referenceTag);

			foreach (var block in result.Blocks)
			{
				var blockId = block.ObjectId;

				if (context.FailedBlocks.Contains(blockId))
					continue;

				try
				{
					// Capture diagnostic values before the block is validated.
					var values = block.Attributes?
						.Where(attribute => designationTags.Contains(attribute.Tag))
						.Select(attribute => $"{attribute.Tag}='{attribute.Value}'")
						.ToArray();

					context.Designations[blockId] = values is { Length: > 0 }
						? string.Join(", ", values)
						: block.BlockName;

					// Pass the enclosing Whiteboxes to the shared extraction logic in outer-to-inner order.
					var enclosingWhiteboxes = result.WhiteBoxesByBlock.TryGetValue(blockId, out var whiteboxes)
						? whiteboxes
						: Array.Empty<IReadOnlyList<(string Tag, string? Value)>>();

					var item = ReadImportBlock(doc, block, context, result, enclosingWhiteboxes);

					if (item != null)
						context.Items.Add(item);
				}
				catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
				{
					context.Fail(blockId, exception.Message);
				}
			}
		}

		/// <summary>
		/// Reads a classified block, extracts its aspect paths, and captures its starting link state.
		/// </summary>
		private ImportBlock? ReadImportBlock(AcAp.Document doc, CadBlock block, ImportContext context, SheetAnalysisData result,
			IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>> enclosingWhiteboxes)
		{
			var behavior = context.Classifier.Resolve(block.BlockName);

			// Leave blocks with other analysis roles to their respective import steps.
			if (behavior is not (
				AnalysisBehavior.EngineeringObject or
				AnalysisBehavior.PhysicalMember or
				AnalysisBehavior.ContactReference or
				AnalysisBehavior.Unspecified))
			{
				return null;
			}

			var xdataId = EngineeringObjectLink.Read(doc.Database, block.ObjectId);
			var registered = _mdbx.CadSymbolLink.GetByBlock(
				context.Document.Id,
				block.ObjectId.Handle.Value);

			var attributes = block.Attributes
				?? throw new InvalidOperationException("Block attributes have not been loaded.");

			if (behavior == AnalysisBehavior.Unspecified)
			{
				// An unrelated block can be skipped if it has no configured attribute or object link.
				var hasMappedAttribute = attributes.Any(attribute =>
					_extractionProfile.AttributeMappings.Values.Contains(
						attribute.Tag, StringComparer.OrdinalIgnoreCase));

				if (!hasMappedAttribute && registered == null && !xdataId.HasValue)
					return null;

				throw new InvalidOperationException(
					$"Block '{block.BlockName}' has no configured analysis behavior. " +
					"Configure its group or a block name rule before analyzing.");
			}

			// Evaluate all configured aspects using the same symbol and Whitebox snapshots.
			var extraction = _objektExtractor.Extract(
				attributes.Select(attribute => (attribute.Tag, (string?)attribute.Value)).ToArray(),
				enclosingWhiteboxes);

			if (!extraction.IsValid)
			{
				throw new InvalidOperationException(string.Join(
					Environment.NewLine,
					extraction.Errors.Select(error => error.Message)));
			}

			ImportBlock item;

			if (behavior == AnalysisBehavior.ContactReference)
			{
				if (!_extractionProfile.AttributeMappings.TryGetValue("ContactReferenceDesignation", out var tag))
					throw new InvalidOperationException("The profile has no ContactReferenceDesignation mapping.");

				var designation = block.GetAttribute(tag);

				if (designation == null || string.IsNullOrWhiteSpace(designation.Value))
					throw new InvalidOperationException($"Contact reference attribute '{tag}' requires a value.");

				item = new ImportBlock(block, designation, extraction.Aspects);
			}
			else
			{
				item = new ImportBlock(
					block,
					extraction.Aspects,
					isPhysicalMember: behavior == AnalysisBehavior.PhysicalMember);
			}

			// A verified copy may keep its registered link while XData still points to the original.
			if (!CanKeepRegisteredCopyLink(doc, context, result, item, registered, xdataId))
				ValidateRegisteredSymbol(registered, xdataId, context.Sheet.Id);

			item.Terminals = Terminals.ReadTerminalAttributes(block, item.IsReferenceContact);

			// Clear an obsolete ID on an unregistered symbol before checking terminal ownership.
			if (registered == null &&
				xdataId is Guid inheritedId &&
				_mdbx.EngineeringObject.GetById(inheritedId) == null)
			{
				EngineeringObjectLink.ClearExpected(doc.Database, block.ObjectId, inheritedId);
				xdataId = null;
			}

			item.OriginalXDataId = xdataId;
			item.RegisteredLink = registered;
			item.LinkedObjectId = ResolveInitialObjectLink(item, registered, xdataId);

			// Capture the stored aspect paths before main symbols can change them.
			ReadOriginalAspectPaths(item, context);

			return item;
		}

		/// <summary>
		/// Verifies that XData supports a registered link when a symbol moves to another sheet.
		/// Rejects an XData identifier that points to a different object still present in MDBX.
		/// </summary>
		private void ValidateRegisteredSymbol(ICadSymbolLink? registered, Guid? xdataId, Guid sheetId)
		{
			if (registered != null &&
				registered.SheetId != sheetId &&
				xdataId != registered.EngineeringObjectId)
			{
				throw new InvalidOperationException(
					"The symbol is registered on another sheet and its XData does not confirm the link.");
			}

			if (registered == null ||
				!xdataId.HasValue ||
				registered.EngineeringObjectId == xdataId.Value)
			{
				return;
			}

			// A GUID missing from this database is stale, not a competing object.
			// GetById also returns deletion-marked objects; these are not stale.
			if (_mdbx.EngineeringObject.GetById(xdataId.Value) != null)
			{
				throw new InvalidOperationException(
					$"The registered symbol link references '{registered.EngineeringObjectId}', " +
					$"but XData references another existing object '{xdataId.Value}'. " +
					"No automatic reassignment was performed.");
			}
		}

		/// <summary>
		/// Returns the engineering object ID from the registered symbol link, when one exists.
		/// Retains an inherited or differing XData identifier for checked replacement after saving.
		/// </summary>
		private static Guid? ResolveInitialObjectLink(ImportBlock item, ICadSymbolLink? registered, Guid? xdataId)
		{
			item.CopiedObjectId =
				registered == null ||
				registered.EngineeringObjectId != xdataId
					? xdataId
					: null;

			// Unregistered symbols continue through designation-based resolution.
			return registered?.EngineeringObjectId;
		}

		/// <summary>
		/// Captures the linked object's assigned aspect paths before import changes them.
		/// </summary>
		private void ReadOriginalAspectPaths(ImportBlock item, ImportContext context)
		{
			if (!item.LinkedObjectId.HasValue)
				return;

			var entity = _mdbx.EngineeringObject.GetById(item.LinkedObjectId.Value)
				?? throw new InvalidOperationException("The linked engineering object no longer exists.");

			if (entity.IsMarkedForDeletion)
				throw new InvalidOperationException("The linked engineering object is marked for deletion.");

			if (entity.ProjectId != context.ProjectId)
				throw new InvalidOperationException("The engineering object belongs to another project.");

			foreach (var store in context.AspectStores)
			{
				item.OriginalAspectPaths[store.Key] = Aspects.AspectStore.ReadAssignedAspectPath(
					entity,
					store.Value,
					context.OriginalAspectPaths[store.Key]);
			}
		}

		/// <summary>
		/// Keeps a registered copy link only when both the copy and its original
		/// can be verified against their stored aspect paths.
		/// </summary>
		private bool CanKeepRegisteredCopyLink(AcAp.Document doc, ImportContext context, SheetAnalysisData result, 
			ImportBlock copy, ICadSymbolLink? registered, Guid? xdataId)
		{
			if (registered == null || registered.SheetId != context.Sheet.Id)
				return false;

			// This check applies when the copy still carries the original object's ID.
			if (xdataId is not Guid sourceObjectId || registered.EngineeringObjectId == sourceObjectId)
				return false;

			var sourceObject = _mdbx.EngineeringObject.GetById(sourceObjectId);
			var copyObject = _mdbx.EngineeringObject.GetById(registered.EngineeringObjectId);

			if (sourceObject == null || copyObject == null)
				return false;

			if (!MatchesStoredDesignation(copyObject, copy.Aspects, context))
				return false;

			var copyHandle = copy.Block.ObjectId.Handle.Value;

			foreach (var link in _mdbx.CadSymbolLink.GetByObjectId(sourceObjectId))
			{
				// The original must still exist as a separate symbol in the same drawing.
				if (link.IsDetached || link.DocumentId != context.Document.Id || link.BlockHandle == copyHandle)
					continue;

				SheetAnalysisData? sourceSheet = result;

				// Read each other sheet at most once during this import.
				if (link.SheetId != context.Sheet.Id &&
					!context.OtherSheets.TryGetValue(link.SheetId, out sourceSheet))
				{
					var sheet = _mdbx.Sheet.GetByDocumentId(context.Document.Id)
						.SingleOrDefault(candidate => candidate.Id == link.SheetId);

					sourceSheet = sheet == null ? null : context.ReadOtherSheet(sheet.SheetNo);
					context.OtherSheets.Add(link.SheetId, sourceSheet);
				}

				if (sourceSheet == null)
					continue;

				var source = sourceSheet.Blocks.FirstOrDefault(
					block => block.ObjectId.Handle.Value == link.BlockHandle);

				if (source == null || source.Attributes == null)
					continue;

				if (!string.Equals(source.BlockName, copy.Block.BlockName, StringComparison.OrdinalIgnoreCase))
					continue;

				if (EngineeringObjectLink.Read(doc.Database, source.ObjectId) != sourceObjectId)
					continue;

				// Extract the original using the Whiteboxes on its own sheet.
				var sourceBoxes = sourceSheet.WhiteBoxesByBlock.TryGetValue(source.ObjectId, out var boxes)
					? boxes
					: Array.Empty<IReadOnlyList<(string Tag, string? Value)>>();

				var extracted = _objektExtractor.Extract(
					source.Attributes.Select(attribute => (attribute.Tag, (string?)attribute.Value)).ToArray(),
					sourceBoxes);

				if (extracted.IsValid && MatchesStoredDesignation(sourceObject, extracted.Aspects, context))
					return true;
			}

			return false;
		}

		/// <summary>
		/// Checks whether the extracted designation matches the active object's stored aspect paths
		/// captured at the start of the import.
		/// </summary>
		private static bool MatchesStoredDesignation(IEngineeringObject entity, IReadOnlyList<IExtractedAspect> aspects, ImportContext context)
		{
			if (entity.ProjectId != context.ProjectId ||
				entity.IsMarkedForDeletion ||
				!aspects.Any(aspect => aspect.Levels.Count > 0) ||
				aspects.Any(aspect => !context.AspectStores.ContainsKey(aspect.Kind)))
			{
				return false;
			}

			foreach (var entry in context.AspectStores)
			{
				var requested = aspects.SingleOrDefault(aspect => aspect.Kind == entry.Key)?.Levels
					?? Array.Empty<string>();

				var stored = AspectStore.ReadAssignedAspectPath(
					entity, entry.Value, context.OriginalAspectPaths[entry.Key]);

				if (!AspectPathHandler.SamePath(requested, stored))
					return false;
			}

			return true;
		}

		/// <summary>
		/// Restores the saved raw designation values in CAD and returns a snapshot with those values.
		/// </summary>
		/// <returns>The original block snapshot if no attribute values needed restoring.</returns>
		private static CadBlock RestoreDesignationValues(AcAp.Document doc, CadBlock block, IReadOnlyDictionary<string, string> savedValues)
		{
			var attributes = block.Attributes
				?? throw new InvalidOperationException("Block attributes have not been loaded.");

			if (!attributes.Any(attribute =>
				savedValues.TryGetValue(attribute.Tag, out var saved) &&
				!string.Equals(attribute.Value, saved, StringComparison.Ordinal)))
			{
				return block;
			}

			using var tr = doc.Database.TransactionManager.StartTransaction();
			var restored = new List<CadAttribute>(attributes.Count);

			foreach (var attribute in attributes)
			{
				if (!savedValues.TryGetValue(attribute.Tag, out var saved) ||
					string.Equals(attribute.Value, saved, StringComparison.Ordinal))
				{
					restored.Add(attribute);
					continue;
				}

				var live = (AcDb.AttributeReference)tr.GetObject(
					attribute.ObjectId, AcDb.OpenMode.ForWrite);

				// Verify that the live attribute still matches the captured attribute before restoring its value.
				if (live.OwnerId != block.ObjectId ||
					!string.Equals(live.Tag, attribute.Tag, StringComparison.OrdinalIgnoreCase) ||
					!string.Equals(live.TextString, attribute.Value, StringComparison.Ordinal))
				{
					throw new InvalidOperationException(
						"The symbol's attributes changed during analysis. Analyze again.");
				}

				live.TextString = saved;

				restored.Add(new CadAttribute(attribute.ObjectId, attribute.OwnerId, attribute.Tag, saved)
				{
					Prompt = attribute.Prompt,
					Default = attribute.Default,
					Height = attribute.Height,
					IsInvisible = attribute.IsInvisible
				});
			}

			tr.Commit();

			return new CadBlock(
				block.ObjectId, block.BlockName, block.Position,
				restored, block.ObjectType, block.Terminals);
		}
	}
}
