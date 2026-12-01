using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bricscad.Parametric;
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
		private void ReadImportBlocks(AcAp.Document doc, SheetAnalysisData result, ImportContext context)
		{
			foreach (var block in result.Blocks)
			{
				try
				{
					// Capture the original text before validation or CAD presentation changes.
					context.Designations[block.ObjectId] =
						$"{_extractor.PlacementAttributeTag}='{block.GetAttribute(_extractor.PlacementAttributeTag)?.Value}', " +
						$"{_extractor.DesignationAttributeTag}='{block.GetAttribute(_extractor.DesignationAttributeTag)?.Value}'";

					var item = ReadImportBlock(doc, block, context);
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

		private ImportBlock? ReadImportBlock(AcAp.Document doc, CadBlock block, ImportContext context)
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

			var attribute = block.GetAttribute(_extractor.DesignationAttributeTag);
			var placement = block.GetAttribute(_extractor.PlacementAttributeTag);

			// Unrelated drawing blocks have neither source attribute nor an object link.
			if (attribute == null && placement == null && !linkedId.HasValue)
				return null;

			if (behavior == AnalysisBehavior.Unspecified)
			{
				throw new InvalidOperationException(
					$"Block '{block.BlockName}' has no configured analysis behavior. " +
					"Configure its group or a block name rule before analyzing.");
			}

			var levels = ExtractLocationLevels(block.Attributes.Select(x => (x.Tag, (string?)x.Value)));
			var item = new ImportBlock(
				block,
				attribute!,
				levels,
				isMember: false,
				behavior: behavior);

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

