using ELPROCAD.CAD.Data.Analysis.Import.Entities;
using ELPROCAD.CAD.Data.Analysis.Import.InternalConnections;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.DataAccess.Repositories.MDBX.Objects;

#if ARX_APP
using AcAp = Autodesk.AutoCAD.ApplicationServices;
using AcDb = Autodesk.AutoCAD.DatabaseServices;
using AcRx = Autodesk.AutoCAD.Runtime;
#elif BRX_APP || PROGECAD_APP
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
using AcRx = Teigha.Runtime;
#endif

namespace ELPROCAD.CAD.Data.Analysis.Import.Document
{
	/// <summary>
	/// Runs the import steps for one analyzed sheet using a shared import context.
	/// </summary>
	internal sealed class SheetImporter
	{
		private readonly ExtractDocument _documents;
		private readonly ImportBlockReader _blocks;
		private readonly Terminals _terminals;
		private readonly MainSymbols _mainSymbols;
		private readonly MemberSymbols _memberSymbols;
		private readonly ObjectFields _objectFields;
		private readonly CadPresentation _cadPresentation;
		private readonly Connections _connections;
		private readonly IEngineeringObjectRepository _engineeringObjects;

		internal SheetImporter(ExtractDocument documents, ImportBlockReader blocks, Terminals terminals, MainSymbols mainSymbols,
			MemberSymbols memberSymbols, ObjectFields objectFields, CadPresentation cadPresentation, Connections connections,
			IEngineeringObjectRepository engineeringObjects)
		{
			_documents = documents ?? throw new ArgumentNullException(nameof(documents));
			_blocks = blocks ?? throw new ArgumentNullException(nameof(blocks));
			_terminals = terminals ?? throw new ArgumentNullException(nameof(terminals));
			_mainSymbols = mainSymbols ?? throw new ArgumentNullException(nameof(mainSymbols));
			_memberSymbols = memberSymbols ?? throw new ArgumentNullException(nameof(memberSymbols));
			_objectFields = objectFields ?? throw new ArgumentNullException(nameof(objectFields));
			_cadPresentation = cadPresentation ?? throw new ArgumentNullException(nameof(cadPresentation));
			_connections = connections ?? throw new ArgumentNullException(nameof(connections));
			_engineeringObjects = engineeringObjects ?? throw new ArgumentNullException(nameof(engineeringObjects));
		}

		/// <summary>
		/// Imports a sheet and returns the processing counts and drawing diagnostics.
		/// </summary>
		/// <param name="doc">The CAD document containing the analyzed sheet.</param>
		/// <param name="analysis">The analysis data for the selected sheet.</param>
		/// <param name="readOtherSheet">Reads another sheet in the current drawing by sheet number.</param>
		/// <param name="verifiedMasterObjectIds">
		/// Optional master object IDs already verified outside the current sheet.
		/// If omitted, new member links are matched against masters resolved on this sheet.
		/// </param>
		public (int CreatedLocations, int ProcessedBlocks, int RemovedSymbolLinks, IReadOnlyList<ImportError> Errors)
			Import(AcAp.Document doc, SheetAnalysisData analysis, Func<string, SheetAnalysisData?> readOtherSheet,
			IEnumerable<Guid>? verifiedMasterObjectIds = null)
		{
			var context = _documents.CreateDocumentContext(doc, analysis, readOtherSheet);

			// Carry forward failures from sheet analysis before reading import blocks.
			foreach (var error in analysis.Errors)
			{
				if (error.BlockId.IsNull || context.FailedBlocks.Add(error.BlockId))
					context.Errors.Add(error);
			}

			_blocks.ReadImportBlocks(doc, analysis, context);
			_terminals.ValidateTerminalPresentations(doc, context);

			var linkedGroups = MainSymbols.GroupLinkedMainSymbols(context);
			MainSymbols.ValidateMainSymbolGroups(linkedGroups, context);

			_mainSymbols.ApplyLinkedMainSymbols(linkedGroups, context);
			MainSymbols.ImportUnlinkedMainSymbols(context, _engineeringObjects);

			// Only successful main symbols can establish new master candidates.
			var masterObjectIds = new HashSet<Guid>(verifiedMasterObjectIds ?? Array.Empty<Guid>());

			foreach (var item in context.Items)
			{
				var blockId = item.Block.ObjectId;

				if (!item.IsMember &&
					!context.FailedBlocks.Contains(blockId) &&
					context.ResolvedObjects.TryGetValue(blockId, out var objectId))
				{
					masterObjectIds.Add(objectId);
				}
			}

			_memberSymbols.ResolveMemberSymbols(context, masterObjectIds);
			_objectFields.ImportObjectFields(context);

			// Connection storage depends on the symbol links and terminals saved here.
			var processedBlocks = _cadPresentation.UpdateCadPresentations(doc, context, analysis);
			var removedLinks = _cadPresentation.ReconcileSymbolLinks(doc, context);
			_connections.StoreConnections(analysis, context);

			return (
			CountCreatedLocations(context),
			processedBlocks,
			removedLinks,
			BuildImportErrors(doc, context));
		}

		/// <summary>
		/// Counts new Location nodes for the existing import result.
		/// </summary>
		private static int CountCreatedLocations(ImportContext context)
		{
			if (!context.AspectStores.TryGetValue(AspectKind.Location, out var locationStore))
				return 0;

			var originalPaths = context.OriginalAspectPaths[AspectKind.Location];

			return locationStore.ReadPaths(context.ProjectId).Keys
				.Count(nodeId => !originalPaths.ContainsKey(nodeId));
		}

		/// <summary>
		/// Adds drawing location details to the collected import errors when available.
		/// </summary>
		private static IReadOnlyList<ImportError> BuildImportErrors(AcAp.Document doc, ImportContext context)
		{
			if (context.Errors.Count == 0)
				return Array.Empty<ImportError>();

			var drawingPath = doc.Name;
			var drawingName = Path.GetFileName(drawingPath);
			var errors = new List<ImportError>(context.Errors.Count);

			using var transaction = doc.Database.TransactionManager.StartOpenCloseTransaction();

			foreach (var (blockId, message) in context.Errors)
			{
				long? handle = null;
				string? layer = null;
				(double X, double Y, double Z)? position = null;

				try
				{
					if (!blockId.IsNull && blockId.IsValid)
					{
						handle = blockId.Handle.Value;

						if (!blockId.IsErased &&
							transaction.GetObject(blockId, AcDb.OpenMode.ForRead) is AcDb.Entity entity)
						{
							layer = entity.Layer;

							if (entity is AcDb.BlockReference block)
							{
								var point = block.Position;
								position = (point.X, point.Y, point.Z);
							}
							else if (entity.Bounds is AcDb.Extents3d bounds)
							{
								position = (
									(bounds.MinPoint.X + bounds.MaxPoint.X) / 2,
									(bounds.MinPoint.Y + bounds.MaxPoint.Y) / 2,
									(bounds.MinPoint.Z + bounds.MaxPoint.Z) / 2);
							}
						}
					}
				}
				catch (AcRx.Exception)
				{
					// Keep the original error if CAD cannot supply the entity details.
				}

				errors.Add(new ImportError(message, drawingName, drawingPath, handle, layer, position));
			}
			return errors.AsReadOnly();
		}
	}
}
