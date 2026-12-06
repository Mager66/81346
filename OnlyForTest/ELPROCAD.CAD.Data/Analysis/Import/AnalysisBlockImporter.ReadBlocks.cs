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

					var item = ReadImportBlock(doc, block, context, enclosingWhiteboxes);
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
			IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>> enclosingWhiteboxes)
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

			ValidateRegisteredSymbol(registered, xdataId, context.Sheet.Id);

			var linkedId = registered?.EngineeringObjectId ?? xdataId;
			if (block.Attributes == null)
				throw new InvalidOperationException("Block attributes have not been loaded.");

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

			ImportBlock item;

			if(behavior == AnalysisBehavior.ContactReference)
			{
				if (!_extractionProfile.AttributeMappings.TryGetValue("ContactReferenceDesignation", out var designationTag))
					throw new InvalidOperationException("The profile has no ContactReferenceDesignation mapping.");

				var attribute = block.GetAttribute(designationTag);

				if (attribute == null || string.IsNullOrWhiteSpace(attribute.Value))
					throw new InvalidOperationException($"Contact reference attribute '{designationTag}' requires a value.");

				var extraction = _objektExtractor.Extract(attributes, enclosingWhiteboxes);

				if (!extraction.IsValid)
					throw new InvalidOperationException(string.Join(Environment.NewLine, extraction.Errors.Select(error => error.Message)));

				var location = extraction.Aspects.SingleOrDefault(aspect => aspect.Kind == AspectKind.Location)
					?? throw new InvalidOperationException("The contact reference has no Location for object matching.");

				item = new ImportBlock(block, attribute, location.Levels.ToArray(), isMember: false, behavior: behavior);
			}
			else
			{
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

				var extraction = _objektExtractor.Extract(attributes, enclosingWhiteboxes);

				if (!extraction.IsValid)
					throw new InvalidOperationException(
						string.Join(Environment.NewLine, extraction.Errors.Select(error => error.Message)));

				item = new ImportBlock(block, extraction.Aspects);
			}

			//item.OriginalXDataId = xdataId;
			//item.RegisteredLink = registered;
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
			ReadOriginalLocation(item, context);
			return item;
		}

		private void ValidateRegisteredSymbol(ICadSymbolLink? registered, Guid? xdataId, Guid sheetId)
		{
			if (registered != null && registered.SheetId != sheetId)
				throw new InvalidOperationException(
					"The CAD symbol is registered on another sheet.");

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
	}
}

