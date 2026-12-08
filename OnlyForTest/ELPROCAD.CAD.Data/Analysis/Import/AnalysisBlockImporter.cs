using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.DataAccess.Repositories.PDSX;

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
		private readonly IPdsxRepository _pdsx;
		private readonly IMdbxRepository _mdbx;
		private readonly CadSymbolLinkReconciler _symbolLinkReconciler;
		private readonly IObjectExtractor _objektExtractor;
		private readonly ExtractionProfile _extractionProfile;

		// TODO: Replace legacy BET1 with DES1 when the symbols are migrated.
		private const string LocationAttributeTag = "BET1";
		// TODO: Load designation syntax from project configuration.
		private const string LocationPrefix = "+";
		private const char LevelSeparator = '.';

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
		public (int CreatedLocations, int ProcessedBlocks, int RemovedSymbolLinks, IReadOnlyList<(AcDb.ObjectId BlockId, string Message)> Errors)
			Import(
			AcAp.Document doc,
			SheetAnalysisData result,
			IReadOnlyDictionary<AcDb.ObjectId, 
			IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>>> whiteBoxesByBlock,
			Func<string, SheetAnalysisData?> readOtherSheet)
		{
			ValidateImportInput(doc, result);
			var context = CreateImportContext(doc, result, readOtherSheet);
			
			ReadImportBlocks(doc, result, context, whiteBoxesByBlock);
			ValidateTerminalPresentations(doc, context);
			var groups = GroupLinkedMainSymbols(context);
			ValidateMainSymbolGroups(groups, context);

			ApplyLinkedMainSymbols(groups, context);
			ImportUnlinkedMainSymbols(context);
			ResolveMemberSymbols(context);

			var finalLocations = _mdbx.Location.GetByProjectId(context.ProjectId)
				.ToDictionary(location => location.Id);
			var processedBlocks = UpdateCadPresentations(doc, context, finalLocations, result);
			var removedLinks = ReconcileSymbolLinks(doc, context);
			StoreConnections(result, context);
			var createdLocations = finalLocations.Keys.Count(id => !context.OriginalLocations.ContainsKey(id));

			return (createdLocations, processedBlocks, removedLinks, context.Errors.AsReadOnly());
		}

		private static bool SamePath(IEnumerable<string> first, IEnumerable<string> second)
		{
			return first.SequenceEqual(
				second,
				StringComparer.OrdinalIgnoreCase);
		}
	}
}

