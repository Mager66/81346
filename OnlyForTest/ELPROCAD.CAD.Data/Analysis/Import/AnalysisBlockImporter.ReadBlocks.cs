using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bricscad.Parametric;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.CAD.Library.CadEntity;
using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;
using ELPROCAD.DataAccess.Contracts.MDBX.Documents;
using ELPROCAD.DataAccess.Contracts.MDBX.Objects;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.DataAccess.Repositories.PDSX;
using FluentValidation.Results;
using static DevExpress.Xpo.Helpers.AssociatedCollectionCriteriaHelper;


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
		/// <summary>Reads each block independently and collects recoverable errors.</summary>
		private void ReadImportBlocks(AcAp.Document doc, SheetAnalysisData result, ImportContext context, 
			IReadOnlyDictionary<AcDb.ObjectId, IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>>> whiteboxesByBlock)
		{
			foreach (var block in result.Blocks)
			{
				try
				{
					context.Designations[block.ObjectId] = block.BlockName;

					var enclosingWhiteboxes = whiteboxesByBlock.TryGetValue(block.ObjectId, out var boxes)
						? boxes
						: Array.Empty<IReadOnlyList<(string Tag, string? Value)>>();

					var item = ReadImportBlock(doc, block, context, enclosingWhiteboxes, result);
					if (item != null)
						context.Items.Add(item);
				}
				catch (Exception exception) when (
					exception is ArgumentException || exception is InvalidOperationException)
				{
					context.Fail(block.ObjectId, exception.Message);
				}
			}
		}

		private ImportBlock? ReadImportBlock(AcAp.Document doc, CadBlock block, ImportContext context,
			IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>> enclosingWhiteboxes, SheetAnalysisData result)
		{
			var behavior = context.Classifier.Resolve(block.BlockName);

			// Exclude non-object roles before reading object links or extracting Location data.
			if (behavior != AnalysisBehavior.EngineeringObject &&
				behavior != AnalysisBehavior.ContactReference &&
				behavior != AnalysisBehavior.Unspecified)
			{
				return null;
			}

			var xdataId = EngineeringObjectLink.Read(doc.Database, block.ObjectId);
			var registered = _mdbx.CadSymbolLink.GetByBlock(
				context.Document.Id, block.ObjectId.Handle.Value);		

			var linkedId = registered?.EngineeringObjectId ?? xdataId;

			// Only restore values when the drawing and MDBX agree on the symbol's identity.
			if(registered != null && xdataId == registered.EngineeringObjectId)
			{
				var savedValues = _mdbx.CadSymbolLink.ReadDesignationValues(registered);

				if (savedValues != null)
					block = RestoreDesignationValues(doc, block, savedValues);
			}

			var attributes = block.Attributes?
				.Select(attribute => (attribute.Tag, (string?)attribute.Value))
				.ToArray()
				?? throw new InvalidOperationException("Block attributes have not been loaded.");

			if(behavior == AnalysisBehavior.Unspecified)
			{
				var hasMappedAttribute = attributes.Any(attribute =>
				_extractionProfile.AttributeMappings.Values.Contains(
					attribute.Tag, StringComparer.OrdinalIgnoreCase));

				if(!hasMappedAttribute && !linkedId.HasValue)
					return null;

				throw new InvalidOperationException(
					$"Block '{block.BlockName}' has no configured analysis behavior. " +
					"Configure its group or a block name rule before analyzing.");
			}

			var isReferenceContact = behavior == AnalysisBehavior.ContactReference;
			CadAttribute? designationAttribute = null;

			if(isReferenceContact)
			{
				// A contact reference has a display designation in addition to its aspect paths.
				if (!_extractionProfile.AttributeMappings.TryGetValue("ContactReferenceDesignation", out var designationTag))
					throw new InvalidOperationException("The profile has no ContactReferenceDesignation mapping.");

				designationAttribute = block.GetAttribute(designationTag);

				if (designationAttribute == null || string.IsNullOrWhiteSpace(designationAttribute.Value))
					throw new InvalidOperationException($"Contact reference attribute '{designationTag}' requires a value.");
			}
			else
			{
				// The symbol must define the configured tags. Optional values may be empty.
				var symbolTags = new HashSet<string>(attributes.Select(attribute => attribute.Tag), StringComparer.OrdinalIgnoreCase);

				var missingTags = _extractionProfile.AspectRules
					.SelectMany(rule => rule.Sources)
					.Where(source => source.Scope == APP.Core.Readers.Model.ExtractionSourceScope.Symbol)
					.Select(source => _extractionProfile.AttributeMappings[source.Role])
					.Distinct(StringComparer.OrdinalIgnoreCase)
					.Where(tag => !symbolTags.Contains(tag))
					.ToArray();

				if (missingTags.Length > 0)
					throw new InvalidOperationException($"The symbol is missing configured attributes: {string.Join(", ", missingTags)}.");
			}

			var extraction = _objektExtractor.Extract(attributes, enclosingWhiteboxes);

			if (!extraction.IsValid)
				throw new InvalidOperationException(string.Join(Environment.NewLine, extraction.Errors.Select(error => error.Message)));

			// Contact references resolve an existing object through the member-symbol flow.
			var item = behavior == AnalysisBehavior.ContactReference
				? new ImportBlock(
					block,
					designationAttribute ?? throw new InvalidOperationException("The contact reference has no designation attribute."),
					extraction.Aspects)
				: new ImportBlock(
					block,
					extraction.Aspects,
					isPhysicalMember: behavior == AnalysisBehavior.PhysicalMember);

			if(!CanKeepRegisteredCopyLink(doc, context, result, item, registered, xdataId))
				ValidateRegisteredSymbol(registered, xdataId, context.Sheet.Id);

			item.Terminals = ReadTerminalAttributes(block, item.IsReferenceContact);

			// Clear an obsolete object ID before validating terminal ownership.
			if(registered == null && xdataId.HasValue && _mdbx.EngineeringObject.GetById(xdataId.Value) == null)
			{
				EngineeringObjectLink.ClearExpected(doc.Database, block.ObjectId, xdataId.Value);
				xdataId = null;
			}



			item.OriginalXDataId = xdataId;
			item.RegisteredLink = registered;

			item.LinkedObjectId = ResolveInitialObjectLink(item, registered, xdataId);

			if(item.LinkedObjectId is Guid objectId)
			{
				var entity = _mdbx.EngineeringObject.GetById(objectId)
					?? throw new InvalidOperationException("The linked engineering object no longer exists.");

				EnsureObjectIsActive(entity);

				if (entity.ProjectId != context.ProjectId)
					throw new InvalidOperationException("The linked object belongs to another project.");

				// Capture the original paths before main symbols can update any aspect tree.
				foreach(var entry in context.AspectStores)
					item.OriginalAspectPaths[entry.Key] = ReadAssignedAspectPath(entity, entry.Value, context.OriginalAspectPaths[entry.Key]);
			}

			return item;
		}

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
		/// Preserves inherited or stale XData for checked replacement after persistence.
		/// </summary>
		private static Guid? ResolveInitialObjectLink(ImportBlock item, ICadSymbolLink? registered,	Guid? xdataId)
		{
			item.CopiedObjectId =
				registered == null ||
				registered.EngineeringObjectId != xdataId
					? xdataId
					: null;

			// Unregistered symbols continue through designation-based resolution.
			return registered?.EngineeringObjectId;
		}

		private void ReadOriginalLocation(ImportBlock item, ImportContext context)
		{
			if (!item.LinkedObjectId.HasValue)
				return;

			var entity = _mdbx.EngineeringObject.GetById(item.LinkedObjectId.Value)
				?? throw new InvalidOperationException("The linked engineering object no longer exists.");
			var location = GetRepresentedLocation(entity, context.ProjectId);

			if (!context.OriginalPaths.TryGetValue(location.Id, out var originalPath))
				throw new InvalidOperationException(
					"The object's location was not found in the project snapshot.");

			item.SourceLocationId = location.Id;
			item.OriginalLevels = originalPath;
		}

		/// <summary>
		/// Accepts inherited XData only when the source is verified and the copy's
		/// registered object matches its own complete aspect designation.
		/// </summary>
		private bool CanKeepRegisteredCopyLink(AcAp.Document doc, ImportContext context, SheetAnalysisData result, ImportBlock copy, ICadSymbolLink? registered, Guid? xdataId)
		{
			if (registered == null ||
				registered.SheetId != context.Sheet.Id ||
				!xdataId.HasValue ||
				registered.EngineeringObjectId == xdataId.Value)
			{
				return false;
			}

			var sourceObject = _mdbx.EngineeringObject.GetById(xdataId.Value);
			var copyObject = _mdbx.EngineeringObject.GetById(registered.EngineeringObjectId);

			if (sourceObject == null || copyObject == null ||
				!MatchesStoredDesignation(copyObject, copy.Aspects, context))
			{
				return false;
			}

			foreach (var link in _mdbx.CadSymbolLink.GetByObjectId(sourceObject.Id))
			{
				if (link.IsDetached ||
					link.DocumentId != context.Document.Id ||					
					link.BlockHandle == copy.Block.ObjectId.Handle.Value)
				{
					continue;
				}

				SheetAnalysisData? sourceSheet = result;

				if (link.SheetId != context.Sheet.Id)
				{
					if (!context.OtherSheets.TryGetValue(link.SheetId, out sourceSheet))
					{
						var sheet = _mdbx.Sheet.GetByDocumentId(context.Document.Id)
							.SingleOrDefault(candidate => candidate.Id == link.SheetId);

						sourceSheet = sheet == null ? null : context.ReadOtherSheet(sheet.SheetNo);
						context.OtherSheets.Add(link.SheetId, sourceSheet);
					}
				}

				if (sourceSheet == null)
					continue;

				var source = sourceSheet.Blocks.FirstOrDefault(block => block.ObjectId.Handle.Value == link.BlockHandle);

				if (source?.Attributes == null ||
					!string.Equals(source.BlockName, copy.Block.BlockName, StringComparison.OrdinalIgnoreCase) ||
					EngineeringObjectLink.Read(doc.Database, source.ObjectId) != sourceObject.Id)
				{
					continue;
				}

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

				var stored = ReadAssignedAspectPath(
					entity, entry.Value, context.OriginalAspectPaths[entry.Key]);

				if (!SamePath(requested, stored))
					return false;
			}

			return true;
		}

		private static CadBlock RestoreDesignationValues(AcAp.Document doc,	CadBlock block,	IReadOnlyDictionary<string, string> savedValues)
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

