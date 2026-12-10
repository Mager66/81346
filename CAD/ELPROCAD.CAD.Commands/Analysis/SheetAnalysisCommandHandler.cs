using ELPROCAD.CAD.Data.Analysis;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.DataAccess.Repositories.PDSX;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.ProjectExplorer.UIs.ProjectExplorerWindow.View;
using Microsoft.Extensions.DependencyInjection;
using Teigha.Geometry;
using ELPROCAD.CAD.Data.Analysis.Import;
using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Library.Analysis.Error;
using ELPROCAD.ProjectExplorer.Services;
using ELPROCAD.APP.Core.AppModel.Names;
using ELPROCAD.CAD.Data.Analysis.Import.Document;
using ELPROCAD.CAD.Data.Analysis.Import.Reference;









#if BRX_APP
using AcAp = Bricscad.ApplicationServices;
using AcGe = Teigha.Geometry;
#endif

namespace ELPROCAD.CAD.Commands.Analysis
{
	internal sealed class SheetAnalysisCommandHandler
	{
		private const string DefinitionFilePath = @"C:\Program Files\ELPROCAD\ELPROCAD Enterprise\CAD\EPCB BlockTable.json";

		private const double DistanceTolerance = 0.001;
		private const double AngularToleranceRadians = Math.PI / 180.0;

		private readonly IServiceProvider _serviceProvider;
		private static ProjectExplorerWindow? _projectExplorer;

		public SheetAnalysisCommandHandler(IServiceProvider serviceProvider) => _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

		public void Execute()
		{
			var doc = AcAp.Application.DocumentManager.MdiActiveDocument;
			if(doc == null)
				return;

			var ed = doc.Editor;

			// Clear drawing from potential error markers
			DrawErrorMarkers.Clear();

			try
			{
				if(!SheetSelectionStore.TryGet(doc, out var titleBlockId))
				{
					ed.WriteMessage("\nIngen blankett är vald.");
					return;
				}

				var runner = new SheetAnalysisRunner();

				var profile = _serviceProvider.GetRequiredService<ExtractionProfile>();

				var result = runner.Run(
					doc.Database,
					titleBlockId,
					DefinitionFilePath,
					DistanceTolerance,
					AngularToleranceRadians,
					profile.WhiteboxAnchorBlockName);

				foreach (var block in result.Blocks)
				{
					var coordinate = result.GetGridCoordinate(block.Position);

					ed.WriteMessage(
						$"\nBlock {block.ObjectId.Handle}: " +
						(coordinate.HasValue
							? $"grid ({coordinate.Value.X}.{coordinate.Value.Y})"
							: "no grid coordinate"));
				}

				

				using (var scope = _serviceProvider.CreateScope())
				{
					var importer = scope.ServiceProvider.GetRequiredService<SheetImporter>();

					// The analysis result already contains the Whitebox context for this sheet.
					// Read another sheet only when the importer needs to verify an existing link.
					var importResult = importer.Import(
						doc,
						result,
						readOtherSheet: sheetNo=>runner.RunBySheetNo(
							doc.Database,
							sheetNo,
							DefinitionFilePath,
							DistanceTolerance,
							AngularToleranceRadians,
							profile.WhiteboxAnchorBlockName));

					// Draw error markers (if any)
					DrawErrorMarkers.Show(ed, importResult.Errors
						.Where(e => e.Position.HasValue)
						.Select(e =>
						{
							var point = e.Position.GetValueOrDefault();
							return (new AcGe.Point3d(point.X, point.Y, point.Z), e.Message);
						}));

					var treeReader = scope.ServiceProvider.GetRequiredService<LocationTreeReader>();
					var lines = treeReader.ReadLines();

					ed.WriteMessage($"\nStored location tree ({lines.Count} nodes):");

					foreach (var line in lines)
						ed.WriteMessage("\n" + line);

					ed.WriteMessage("\nStored document and object associations:");

					foreach (var line in treeReader.ReadObjectLines())
						ed.WriteMessage("\n" + line);

					ed.WriteMessage(
						$"\nLocation nodes created: {importResult.CreatedLocations}" +
						$"\nBlocks processed: {importResult.ProcessedBlocks}" +
						$"\nImport errors: {importResult.Errors.Count}");

					foreach (var error in importResult.Errors)
					{
						var handle = error.Handle is long value ? value.ToString("X") : "-";
						var position = error.Position is { } point
							? FormattableString.Invariant($"({point.X:0.###},{point.Y:0.###},{point.Z:0.###}")
							: "-";

						ed.WriteMessage(
							$"\n{error.DrawingName} | Layer {error.Layer ?? "-"} | {position} | " +
							$"Handle {handle}: {error.Message}");
					}						

					ShowProjectExplorer(
						scope.ServiceProvider.GetRequiredService<IPdsxRepository>(),
						scope.ServiceProvider.GetRequiredService<IMdbxRepository>());
				}

				ed.WriteMessage(
					$"\nDocument: {doc.Name}" +
					$"\nDrawing type: {(result.TitleBlock.IsMultiSheet ? "Multi-sheet" : "Single-sheet")}" +
					$"\nSheet: {result.TitleBlock.SheetNo}" +
					$"\nTitle block layer: {result.TitleBlock.SheetLayer}" +
					$"\nAnalysis layers: {(result.TitleBlock.IsMultiSheet ? result.TitleBlock.SheetLayer : "All except 0")}" +
					$"\nBlock: {result.Blocks.Count}" +
					$"\nUttag: {result.Blocks.Sum(block => block.Terminals.Count)}" +
					$"\nÖppna polylines: {result.Polylines.Count(polyline => !polyline.IsClosed)}" +
					$"\nSlutna polylines: {result.Polylines.Count(polyline => polyline.IsClosed)}" +
					$"\nLedningsnät: {result.Networks.Count}");

				foreach (var network in result.Networks)
				{
					var terminals = network.Terminals.Select(terminal => $"{terminal.BlockId.Handle}:{terminal.Number}");

					ed.WriteMessage(
						$"\nNät {network.Number}: " +
						$"{network.PolylineIds.Count} ledare, " +
						$"{network.Junctions.Count} förgreningspunkter, " +
						$"uttag [{string.Join(", ", terminals)}]");
				}

				ed.WriteMessage("\n--- GRID DIAGNOSTICS ---");

				foreach (var line in result.GetGridDiagnostics())
					ed.WriteMessage("\n" + line);

				foreach (var block in result.Blocks)
				{
					var designation = block.GetAttribute("BET1")?.Value ?? "<missing>";

					ed.WriteMessage(
						$"\nBlock {block.ObjectId.Handle}, " +
						$"name='{block.BlockName}', BET1='{designation}': " +
						result.DescribeGridPosition(block.Position));
				}

				ed.WriteMessage("\n--- END GRID DIAGNOSTICS ---");

			}
			catch (Exception exception)
			{
				ed.WriteMessage($"\nAnalysen kunde inte slutföras: {exception.Message}");
			}
		}

		public void ExecuteReferences()
		{
			var doc = AcAp.Application.DocumentManager.MdiActiveDocument;

			if (doc == null)
				return;

			var ed = doc.Editor;

			try
			{
				if (!SheetSelectionStore.TryGet(doc, out var titleBlockId))
				{
					ed.WriteMessage("\nSelect a title block first.");
					return;
				}

				using var scope = _serviceProvider.CreateScope();
				var profile = scope.ServiceProvider.GetRequiredService<ExtractionProfile>();

				var sheetAnalysis = new SheetAnalysisRunner().Run(
					doc.Database,
					titleBlockId,
					DefinitionFilePath,
					DistanceTolerance,
					AngularToleranceRadians,
					profile.WhiteboxAnchorBlockName);

				var crossReference = scope.ServiceProvider.GetRequiredService<CrossReference>();

				// Use the Whitebox context already read for the selected sheet.
				var result = crossReference.UpdateReferenceContacts(doc, titleBlockId, sheetAnalysis.WhiteBoxesByBlock);

				ed.WriteMessage(
					$"\nReferences updated: {result.Updated}; " +
					$"unchanged: {result.Unchanged}; " +
					$"errors: {result.Errors.Count}");

				foreach (var error in result.Errors)
					ed.WriteMessage("\n" + error);
			}
			catch (Exception exception)
			{
				ed.WriteMessage(
					$"\nReference update failed: {exception.Message}");
			}
		}

		/// <summary>
		/// Opens the explorer or refreshes the existing window after analysis.
		/// </summary>
		private static void ShowProjectExplorer(IPdsxRepository pdsx, IMdbxRepository mdbx)
		{
			var projects = pdsx.Project.GetAll();

			if (projects.Count != 1)
			{
				throw new InvalidOperationException(
					"The analysis database must contain exactly one project.");
			}

			var projectId = projects[0].Id;
			var setting = pdsx.ProjectSettings.GetByKey(projectId, KnownProjectSettingsKey.ActiveAspects);
			var activeAspects=(setting?.Value ?? string.Empty)
				.Split(new[] {','}, StringSplitOptions.RemoveEmptyEntries)
				.Select(aspect=>aspect.Trim())
				.Where(aspect=>aspect.Length > 0)
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.ToArray();

			if (_projectExplorer != null)
			{
				ProjectExplorerLoader.Load(_projectExplorer, pdsx, mdbx, projects[0].Id, activeAspects);
				_projectExplorer.Activate();
				return;
			}



			var window = new ProjectExplorerWindow();
			ProjectExplorerLoader.Load(window, pdsx, mdbx, projects[0].Id, activeAspects);

			window.Closed += (_, _) => _projectExplorer = null;

			AcAp.Application.ShowModelessWindow(
				AcAp.Application.MainWindow.Handle,
				window);

			_projectExplorer = window;
		}
	}
}
