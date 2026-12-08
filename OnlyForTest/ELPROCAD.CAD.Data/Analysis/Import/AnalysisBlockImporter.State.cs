using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.CAD.Library.CadEntity;
using ELPROCAD.DataAccess.Analysis.BlockNames;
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
		/// <summary>State belonging to one import call; never retained on the importer instance.</summary>
		private sealed class ImportContext
		{
			internal Guid ProjectId { get; }

			internal IDocument Document { get; }

			internal ISheet Sheet { get; }

			internal IReadOnlyDictionary<Guid, ILocation> OriginalLocations { get; }

			internal IReadOnlyDictionary<Guid, string[]> OriginalPaths { get; }

			internal List<ImportBlock> Items { get; } = new();

			internal List<(AcDb.ObjectId BlockId, string Message)> Errors { get; } = new();

			internal HashSet<AcDb.ObjectId> FailedBlocks { get; } = new();

			internal Dictionary<AcDb.ObjectId, Guid> ResolvedObjects { get; } = new();

			internal Dictionary<AcDb.ObjectId, string> Designations { get; } = new();

			internal Dictionary<AspectKind, AspectStore> AspectStores { get; }

			internal Dictionary<AspectKind, IReadOnlyDictionary<Guid, string[]>> OriginalAspectPaths {  get; }

			internal IBlockNameClassifier Classifier { get; }

			internal HashSet<AcDb.ObjectId> MissingMasterBlocks { get; } = new();

			internal Func<string, SheetAnalysisData?> ReadOtherSheet { get; }

			internal Dictionary<Guid, SheetAnalysisData?> OtherSheets { get; } = new();

			internal ImportContext(Guid projectId, IDocument document, ISheet sheet,
				IReadOnlyDictionary<Guid, ILocation> locations, IBlockNameClassifier classifier,
				Dictionary<AspectKind, AspectStore> aspectStores,
				Func<string, SheetAnalysisData?> readOtherSheet)
			{
				ProjectId = projectId;
				Document = document;
				Sheet = sheet;
				OriginalLocations = locations;
				OriginalPaths = locations.Values.ToDictionary(location => location.Id,
					location => ReadPath(location.Id, locations));
				Classifier = classifier	?? throw new ArgumentNullException(nameof(classifier));

				AspectStores = aspectStores;
				OriginalAspectPaths = aspectStores.ToDictionary(entry => entry.Key, entry => entry.Value.ReadPaths(projectId));
				ReadOtherSheet = readOtherSheet;
			}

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

		private sealed class ImportBlock
		{
			internal IReadOnlyList<IExtractedAspect> Aspects { get; } = Array.Empty<IExtractedAspect>();

			internal Dictionary<AspectKind, IReadOnlyList<string>> OriginalAspectPaths { get; } = new();

			internal ImportBlock(CadBlock block, IReadOnlyList<IExtractedAspect> aspects, bool isPhysicalMember = false)
			{
				Block = block;
				Aspects = aspects;
				IsMember = isPhysicalMember;

				// Existing Location consumers use this view of the complete extraction result.
				RequestedLevels = aspects
					.SingleOrDefault(aspect => aspect.Kind == AspectKind.Location)
					?.Levels.ToArray() ?? Array.Empty<string>();
			}

			internal ImportBlock(CadBlock block, CadAttribute designationAttribute, IReadOnlyList<IExtractedAspect> aspects) : this(block, aspects)
			{				
				Attribute = designationAttribute;
				IsReferenceContact = true;
				IsMember = true;
			}

			internal CadBlock Block { get; }

			internal CadAttribute? Attribute { get; }

			internal bool IsReferenceContact { get; }

			internal string[] RequestedLevels { get; }

			internal bool IsMember { get; }

			internal Guid? LinkedObjectId { get; set; }

			internal Guid? OriginalXDataId { get; set; }
			internal ICadSymbolLink? RegisteredLink { get; set; }
			internal IReadOnlyList<(string Tag, string Designation)> Terminals { get; set; }
				= Array.Empty<(string Tag, string Designation)>();

			/// <summary>
			/// Gets or sets the object identifier inherited by a copied main symbol.
			/// Null indicates that the block has not been classified as a copy.
			/// </summary>
			internal Guid? CopiedObjectId { get; set; }

			internal Guid? SourceLocationId { get; set; }

			internal string[] OriginalLevels { get; set; } = Array.Empty<string>();

			internal bool IsPhysicalMember => IsMember && !IsReferenceContact;
		}
	}
}

