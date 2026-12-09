using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.DataAccess.Repositories.PDSX;

#if ARX_APP
using AcAp = Autodesk.AutoCAD.ApplicationServices;
using AcDb = Autodesk.AutoCAD.DatabaseServices;
using AcTrx = Autodesk.AutoCAD.Runtime;
#elif BRX_APP
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
using AcTrx = Teigha.Runtime;
#endif

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	public sealed partial class AnalysisBlockImporter
	{
		private readonly IPdsxRepository _pdsx;
		private readonly IMdbxRepository _mdbx;
		private readonly CadSymbolLinkReconciler _symbolLinkReconciler;
		private readonly IObjectExtractor _objektExtractor;
		private readonly ExtractionProfile _extractionProfile;

		//// TODO: Replace legacy BET1 with DES1 when the symbols are migrated.
		//private const string LocationAttributeTag = "BET1";
		//// TODO: Load designation syntax from project configuration.
		//private const string LocationPrefix = "+";
		//private const char LevelSeparator = '.';

		// Retained for compatibility; per-block copy state lives in ImportBlock.
		internal Guid? CopiedObjectId { get; set; }

		public AnalysisBlockImporter(IPdsxRepository pdsx, IMdbxRepository mdbx, CadSymbolLinkReconciler symbolLinkReconciler, 
			IObjectExtractor objectExtractor, ExtractionProfile extractionProfile)
		{
			_pdsx = pdsx ?? throw new ArgumentNullException(nameof(pdsx));
			_mdbx = mdbx ?? throw new ArgumentNullException(nameof(mdbx));
			_symbolLinkReconciler = symbolLinkReconciler ?? throw new ArgumentNullException(nameof(symbolLinkReconciler));
			_objektExtractor = objectExtractor ?? throw new ArgumentNullException(nameof(objectExtractor));
			_extractionProfile = extractionProfile ?? throw new ArgumentNullException(nameof(extractionProfile));
		}

		/// <summary>Imports one sheet, applies CAD presentation changes and reconciles missing links.</summary>
		public (int CreatedLocations, int ProcessedBlocks, int RemovedSymbolLinks,
			IReadOnlyList<ImportError> Errors)
			Import(
			AcAp.Document doc,
			SheetAnalysisData result,
			IReadOnlyDictionary<AcDb.ObjectId, 
			IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>>> whiteBoxesByBlock,
			Func<string, SheetAnalysisData?> readOtherSheet)
		{
			ValidateImportInput(doc, result);
			var context = CreateImportContext(doc, result, readOtherSheet);
			
			foreach(var error in result.Errors) 
				context.Errors.Add(error);	

			ReadImportBlocks(doc, result, context, whiteBoxesByBlock);
			ValidateTerminalPresentations(doc, context);
			var groups = GroupLinkedMainSymbols(context);
			ValidateMainSymbolGroups(groups, context);

			ApplyLinkedMainSymbols(groups, context);
			ImportUnlinkedMainSymbols(context);
			ResolveMemberSymbols(context);

			ImportObjectFields(context);

			var finalLocations = _mdbx.Location.GetByProjectId(context.ProjectId)
				.ToDictionary(location => location.Id);
			var processedBlocks = UpdateCadPresentations(doc, context, finalLocations, result);
			var removedLinks = ReconcileSymbolLinks(doc, context);
			StoreConnections(result, context);
			var createdLocations = finalLocations.Keys.Count(id => !context.OriginalLocations.ContainsKey(id));

			return (createdLocations, processedBlocks, removedLinks, BuildImportErrors(doc, context.Errors));
		}

		private static bool SamePath(IEnumerable<string> first, IEnumerable<string> second)
		{
			return first.SequenceEqual(
				second,
				StringComparer.OrdinalIgnoreCase);
		}

		private static IReadOnlyList<ImportError> BuildImportErrors(AcAp.Document doc, IEnumerable<(AcDb.ObjectId BlockId, string Message)> errors)
		{
			var drawingPath = doc.Name;
			var drawingName = Path.GetFileName(drawingPath);
			var result = new List<ImportError>();

			using var transaction = doc.Database.TransactionManager.StartOpenCloseTransaction();

			foreach (var error in errors)
			{
				long? handle = null;
				string? layer = null;
				(double X, double Y, double Z)? position = null;

				try
				{
					if (!error.BlockId.IsNull && error.BlockId.IsValid)
					{
						handle = error.BlockId.Handle.Value;

						if (!error.BlockId.IsErased &&
							transaction.GetObject(error.BlockId, AcDb.OpenMode.ForRead) is AcDb.Entity entity)
						{
							layer = entity.Layer;

							if (entity is AcDb.BlockReference block)
							{
								var point = block.Position;
								position = (point.X, point.Y, point.Z);
							}
							else
							{
								var bounds = entity.GeometricExtents;
								position = (
									(bounds.MinPoint.X + bounds.MaxPoint.X) / 2,
									(bounds.MinPoint.Y + bounds.MaxPoint.Y) / 2,
									(bounds.MinPoint.Z + bounds.MaxPoint.Z) / 2);
							}
						}
					}
				}
				catch (AcTrx.Exception)
				{
					// Keep the original error and any metadata already read.
				}

				result.Add(new ImportError(
					error.Message, drawingName, drawingPath, handle, layer, position));
			}

			return result.AsReadOnly();
		}
	}
}

