using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Data.Analysis.Import.Aspects;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.DataAccess.Contracts.MDBX.Documents;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.DataAccess.Repositories.PDSX;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

#if ARX_APP
using AcAp = Autodesk.AutoCAD.ApplicationServices;
using AcDb = Autodesk.AutoCAD.DatabaseServices;
#elif BRX_APP
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
#endif

namespace ELPROCAD.CAD.Data.Analysis.Import.Document
{
	/// <summary>
	/// Validates the project's aspect structure, registers the drawing and sheet,
	/// and creates the context for a sheet import.
	/// </summary>
	internal sealed class ExtractDocument
	{
		private readonly IPdsxRepository _pdsx;
		private readonly IMdbxRepository _mdbx;
		private readonly BlockClassifierFactory _blockClassifierFactory;
		private readonly AspectStoreFactory _aspectStoreFactory;
		private readonly ExtractionProfile _extractionProfile;

		internal ExtractDocument(IPdsxRepository pdsx, IMdbxRepository mdbx, BlockClassifierFactory blockClassifierFactory,
			AspectStoreFactory aspectStoreFactory, ExtractionProfile extractionProfile)
		{
			_pdsx = pdsx ?? throw new ArgumentNullException(nameof(pdsx));
			_mdbx = mdbx ?? throw new ArgumentNullException(nameof(mdbx));
			_blockClassifierFactory = blockClassifierFactory ?? throw new ArgumentNullException(nameof(blockClassifierFactory));
			_aspectStoreFactory = aspectStoreFactory ?? throw new ArgumentNullException(nameof(aspectStoreFactory));
			_extractionProfile = extractionProfile ?? throw new ArgumentNullException(nameof(extractionProfile));
		}

		/// <summary>
		/// Validates every flat aspect before registering the drawing and sheet.
		/// </summary>
		internal ImportContext CreateDocumentContext(AcAp.Document doc, SheetAnalysisData result, Func<string, SheetAnalysisData?> readOtherSheet)
		{
			ValidateImportInput(doc, result);

			var projects = _pdsx.Project.GetAll();

			if (projects.Count != 1)
				throw new InvalidOperationException("The analysis database must contain exactly one project.");

			var project = projects[0];
			var classifier = _blockClassifierFactory.CreateBlockClassifier();
			var aspectStores = _aspectStoreFactory.CreateAspectStores();

			foreach (var rule in _extractionProfile.AspectRules)
			{
				if (rule.Structure != ExtractionStructure.Flat)
					continue;

				if (!Enum.TryParse<AspectKind>(rule.Aspect, ignoreCase: true, out var kind) ||
					!aspectStores.TryGetValue(kind, out var store))
					throw new InvalidOperationException($"Aspect '{rule.Aspect}' has no registered store.");

				// A flat aspect can only contain root nodes
				if (store.ReadPaths(project.Id).Values.Any(path => path.Length > 1))
					throw new InvalidOperationException($"The profile requires a flat '{rule.Aspect}' aspect, but the project contains nested nodes.");

			}

			// Supply the Location snapshot still required by the ImportContext constructor.
			var locations = _mdbx.Location.GetByProjectId(project.Id)
				.ToDictionary(location => location.Id);

			var document = GetOrCreateDocument(project.Id, doc.Name);
			var sheet = GetOrCreateSheet(document.Id, result.TitleBlock.SheetNo, result.TitleBlock.IsMultiSheet);

			return new ImportContext(
				project.Id,
				document,
				sheet,
				locations,
				classifier,
				aspectStores,
				readOtherSheet);
		}

		internal static void ValidateImportInput(AcAp.Document doc, SheetAnalysisData result)
		{
			if (doc == null)
				throw new ArgumentNullException(nameof(doc));

			if (result == null)
				throw new ArgumentNullException(nameof(result));

			if (!Path.IsPathRooted(doc.Name))
				throw new InvalidOperationException("Save the drawing before importing.");

			if (string.IsNullOrWhiteSpace(result.TitleBlock.SheetNo))
				throw new InvalidOperationException("The title block does not contain a sheet number.");
		}

		/// <summary>
		/// Finds the drawing in the specified project by its full path.
		/// Registers it with the file format matching its extension if it is missing.
		/// </summary>
		private IDocument GetOrCreateDocument(Guid projectId, string drawingPath)
		{
			var path = Path.GetFullPath(drawingPath);
			var name = Path.GetFileName(path);

			var existing = _mdbx.Document.GetAll()
				.SingleOrDefault(document =>
					document.ProjectId == projectId &&
					string.Equals(
						document.Name,
						name,
						StringComparison.OrdinalIgnoreCase) &&
					string.Equals(
						document.Path,
						path,
						StringComparison.OrdinalIgnoreCase));

			if (existing != null)
				return existing;

			var format = _pdsx.FileFormat.GetByExtension(
				Path.GetExtension(path));

			if (format == null)
				throw new InvalidOperationException(
					$"No file format is registered for '{Path.GetExtension(path)}'.");

			return RepositoryResult.Require(_mdbx.Document.Create(
				projectId,
				format.Id,
				name,
				path));
		}

		/// <summary>
		/// Finds or creates a sheet by number. If a single-sheet drawing is renumbered,
		/// updates the existing sheet to preserve its ID and symbol links.
		/// </summary>
		/// <exception cref="InvalidOperationException">
		/// The drawing has one title block but more than one sheet is registered in MDBX.
		/// </exception>
		private ISheet GetOrCreateSheet(Guid documentId, string sheetNo, bool isMultiSheet)
		{
			var sheets = _mdbx.Sheet.GetByDocumentId(documentId);

			if (!isMultiSheet)
			{
				if (sheets.Count > 1)
				{
					throw new InvalidOperationException(
						"The drawing has one title block but multiple stored sheets. " +
						"Resolve the sheet mapping before importing.");
				}

				if (sheets.Count == 1)
				{
					var sheet = sheets[0];

					if (string.Equals(sheet.SheetNo, sheetNo, StringComparison.Ordinal))
						return sheet;

					// Preserve the sheet identity and all existing symbol links.
					sheet.SheetNo = sheetNo;

					return RepositoryResult.Require(_mdbx.Sheet.Update(sheet));
				}
			}

			var existing = sheets
				.SingleOrDefault(sheet =>
					string.Equals(
						sheet.SheetNo,
						sheetNo,
						StringComparison.OrdinalIgnoreCase));

			return existing ?? RepositoryResult.Require(
				_mdbx.Sheet.Create(documentId, sheetNo));
		}
	}
}
