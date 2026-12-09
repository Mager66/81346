using ELPROCAD.CAD.Data.Analysis.Import.Aspects;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.DataAccess.Analysis.BlockNames;
using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;
using ELPROCAD.DataAccess.Contracts.MDBX.Documents;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

#if ARX_APP
using AcDb = Autodesk.AutoCAD.DatabaseServices;
#elif BRX_APP
using AcDb = Teigha.DatabaseServices;
#endif

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	/// <summary>
	/// Holds the initial database snapshots and working state for a single sheet import.
	/// </summary>
	internal sealed class ImportContext
	{
		internal

		internal Guid ProjectId { get; }

		internal IDocument Document { get; }

		internal ISheet Sheet { get; }

		/// <summary>
		/// Location nodes as they existed before import, indexed by node ID.
		/// </summary>
		internal IReadOnlyDictionary<Guid, ILocation> OriginalLocations { get; }

		/// <summary>
		/// Original Location paths used by Location-specific import steps.
		/// </summary>
		internal IReadOnlyDictionary<Guid, string[]> OriginalPaths { get; }

		/// <summary>
		/// CAD symbols collected for processing on the current sheet.
		/// </summary>
		internal List<ImportBlock> Items { get; } = new();

		/// <summary>
		/// Errors collected during import, associated with a CAD object when available.
		/// </summary>
		internal List<(AcDb.ObjectId BlockId, string Message)> Errors { get; } = new();

		/// <summary>
		/// Symbols that subsequent import steps must skip.
		/// </summary>
		internal HashSet<AcDb.ObjectId> FailedBlocks { get; } = new();

		/// <summary>
		/// Maps CAD object IDs to the engineering object IDs resolved during import.
		/// </summary>
		internal Dictionary<AcDb.ObjectId, Guid> ResolvedObjects { get; } = new();

		/// <summary>
		/// Symbol designations used to identify blocks in error messages.
		/// </summary>
		internal Dictionary<AcDb.ObjectId, string> Designations { get; } = new();

		/// <summary>
		/// Provides tree access and membership operations for each registered aspect.
		/// </summary>
		internal Dictionary<AspectKind, AspectStore> AspectStores { get; }

		/// <summary>
		/// Root-to-node paths captured before import, indexed by aspect and node ID.
		/// </summary>
		internal Dictionary<AspectKind, IReadOnlyDictionary<Guid, string[]>> OriginalAspectPaths { get; }

		/// <summary>
		/// Determines the analysis behavior of a symbol from its block name.
		/// </summary>
		internal IBlockNameClassifier Classifier { get; }

		/// <summary>
		/// Symbols for which no matching master object could be resolved.
		/// </summary>
		internal HashSet<AcDb.ObjectId> MissingMasterBlocks { get; } = new();

		/// <summary>
		/// Reads analysis data for another sheet in the current drawing by sheet number.
		/// </summary>
		internal Func<string, SheetAnalysisData?> ReadOtherSheet { get; }

		/// <summary>
		/// Caches other sheet lookups by sheet ID, including unsuccessful lookups.
		/// </summary>
		internal Dictionary<Guid, SheetAnalysisData?> OtherSheets { get; } = new();

		/// <summary>
		/// Captures the original aspect paths before import steps modify the database.
		/// </summary>
		internal ImportContext(Guid projectId, IDocument document, ISheet sheet,
				IReadOnlyDictionary<Guid, ILocation> locations, IBlockNameClassifier classifier,
				Dictionary<AspectKind, AspectStore> aspectStores,
				Func<string, SheetAnalysisData?> readOtherSheet)
		{
			ProjectId = projectId;
			Document = document;
			Sheet = sheet;
			OriginalLocations = locations;

			OriginalPaths = locations.Values.ToDictionary(
				location => location.Id,
				location => AspectPathHandler.ReadPath(location.Id, locations));

			//OriginalPaths = locations.Values.ToDictionary(location => location.Id,
			//	location => ReadPath(location.Id, locations));
			Classifier = classifier ?? throw new ArgumentNullException(nameof(classifier));

			AspectStores = aspectStores;
			OriginalAspectPaths = aspectStores.ToDictionary(entry => entry.Key, entry => entry.Value.ReadPaths(projectId));
			ReadOtherSheet = readOtherSheet;
		}

		// <summary>
		// Records the first failure for a block and excludes it from later import steps.
		// </summary>
		internal void Fail(AcDb.ObjectId blockId, string message)
		{
			if (!FailedBlocks.Add(blockId))
				return;

			var text = Designations.TryGetValue(blockId, out var desdignation)
				&& !string.IsNullOrWhiteSpace(desdignation)
				? $"{desdignation}:{message}"
				: message;

			Errors.Add((blockId, $"{text}: {message}"));
		}
	}
}
