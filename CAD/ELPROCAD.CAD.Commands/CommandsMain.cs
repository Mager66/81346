using ELPROCAD.CAD.Commands.Analysis;
using ELPROCAD.CAD.Commands.Insertion;
using ELPROCAD.CAD.Commands.Utils;
using ELPROCAD.CAD.Data;
using ELPROCAD.CAD.Data.Analysis;
using ELPROCAD.CAD.Data.CRUD.Classification;
using ELPROCAD.CAD.Data.Model.Tests;
using ELPROCAD.CAD.Data.Provider;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.CAD.Library.Analysis.TitleBlocks;
using ELPROCAD.CAD.Library.AppModel.Names;
using ELPROCAD.DataAccess.Repositories.PDSX;
using Microsoft.Extensions.DependencyInjection;
using System.Data.Common;
using System.IO;
using Teigha.DatabaseServices;
using VistaDB;



#if BRX_APP
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
using AcEd = Bricscad.EditorInput;
using AcTrx = Teigha.Runtime;
#endif

[assembly: AcTrx.ExtensionApplication(typeof(ELPROCAD.CAD.Commands.CommandsMain))]
[assembly: AcTrx.CommandClass(typeof(ELPROCAD.CAD.Commands.CommandsMain))]

namespace ELPROCAD.CAD.Commands
{
	public sealed class CommandsMain : AcTrx.IExtensionApplication
	{
		private static ServiceProvider? _serviceProvider;

		const string projectDirectory = @"C:\LEA\81346\TestProject";
		private const string WhiteboxBlockPath = @"C:\LEA\81346\CadBlocks\81346\Whitebox.dwg";


		public void Initialize()
		{
			AcAp.Application.DocumentManager.MdiActiveDocument.Editor.WriteMessage("Hej Svejs");
			AcAp.Application.DocumentManager.DocumentBecameCurrent += DocumentManager_DocumentBecameCurrent;
			ConnectToDb();
		}

		private void DocumentManager_DocumentBecameCurrent(object sender, AcAp.DocumentCollectionEventArgs e)
		{
			var doc = AcAp.Application.DocumentManager.MdiActiveDocument;
			if (doc == null)
				return;

			if (SheetSelectionStore.TryGet(doc, out _))
				return;

			using var tr = doc.Database.TransactionManager.StartTransaction();

			var bt = (AcDb.BlockTable)tr.GetObject(doc.Database.BlockTableId, AcDb.OpenMode.ForRead);

			var reader = new TitleBlockReader();

			var titleBlocks = reader.Read(tr, bt[AcDb.BlockTableRecord.ModelSpace]);

			TitleBlockInfo? selected = null;

			if (titleBlocks.Count == 1)
				selected = titleBlocks[0];
			else if (titleBlocks.Count > 1)
			{
				var clayer = (AcDb.LayerTableRecord)tr.GetObject(doc.Database.Clayer, AcDb.OpenMode.ForRead);

				var matches = titleBlocks
					.Where(block => string.Equals(
						block.SheetLayer,
						clayer.Name,
						StringComparison.OrdinalIgnoreCase))
					.ToList();

				if (matches.Count == 1)
					selected = matches[0];
			}
			tr.Commit();

			SheetSelectionStore.Clear(doc.Database);

			if (selected != null)
				SheetSelectionStore.Set(doc, selected.ObjectId);

		}

		public void Terminate()
		{
			_serviceProvider?.Dispose();
			_serviceProvider = null;
		}

		[AcTrx.CommandMethod("ELP_ANALYZE", AcTrx.CommandFlags.Modal)]
		public static void AnalyzeSheet()
		{
			if (_serviceProvider == null)
				throw new InvalidOperationException("Database access has not been initialized.");

			new SheetAnalysisCommandHandler(_serviceProvider).Execute();
		}

		[AcTrx.CommandMethod("ELP_X", AcTrx.CommandFlags.Modal)]
		public static void ExtractFromDb()
		{
			if (_serviceProvider == null)
				throw new InvalidOperationException("Database access has not been initialized.");

			new SheetAnalysisCommandHandler(_serviceProvider).ExecuteReferences();
		}

		private static void ConnectToDb()
		{
			Directory.CreateDirectory(projectDirectory);
			var dbPath = Path.Combine(projectDirectory, "ELPROCAD.pdsx");

			var connectionStringBuilder = new DbConnectionStringBuilder
			{
				["XpoProvider"] = "VistaDB6",
				["Data Source"] = dbPath,
				["Open Mode"] = VistaDBDatabaseOpenMode.MultiProcessReadWrite.ToString()
			};

			var services = new ServiceCollection();

			services.AddElprocadDataAccess(connectionStringBuilder.ConnectionString);

			services.AddAnalysisDataAccess(Path.Combine(projectDirectory, "AnalysisTest"));

			_serviceProvider = services.BuildServiceProvider();

			using (var scope = _serviceProvider.CreateScope())
			{
				var reconciler = scope.ServiceProvider.GetRequiredService<CadSymbolLinkReconciler>();
			}

			using (var scope = _serviceProvider.CreateScope())
			{
				try
				{
					scope.ServiceProvider
						.GetRequiredService<DatabaseInitializer>()
						.Initialize();
				}
				catch (Exception ex)
				{

				}
			}
		}

		//[AcTrx.CommandMethod("TestValidations")]
		//public static void TestValidations()
		//{
		//	var queryMain = _serviceProvider?.GetRequiredService<QueryMainClassification>();

		//	queryMain.Create(abbrevation: "ABC", tooltip: "Kurres tips!", image: "");

		//	var win = new MainWindow(queryMain);
		//	AcAp.Application.ShowModelessWindow(AcAp.Application.MainWindow.Handle, win);
		//}

		[AcTrx.CommandMethod("TEST_POCO")]
		public static void TestPoco()
		{
			var scopeFactory = _serviceProvider
				.GetRequiredService<IServiceScopeFactory>();

			var test = new PocoPersistenceTest(scopeFactory);

			//var result = test.Run();
			var result = test.RunConcurrency();

			AcAp.Application.DocumentManager.MdiActiveDocument
				.Editor.WriteMessage("\n" + result);
		}

		#region Inserts

		[AcTrx.CommandMethod("ELP_INSERT_WHITEBOX", AcTrx.CommandFlags.Modal)]
		public static void InsertWhitebox()
		{
			if (_serviceProvider == null)
				throw new InvalidOperationException("Database access has not been initialized.");

			var doc = AcAp.Application.DocumentManager.MdiActiveDocument;
			if (doc == null)
				return;

			var project = _serviceProvider
				.GetRequiredService<IPdsxRepository>()
				.Project
				.GetAll()
				.SingleOrDefault();

			var ed = doc.Editor;

			if (project == null)
			{
				ed.WriteMessage("\nExactly one project is required.");
				return;
			}

			var setting = _serviceProvider.GetRequiredService<IPdsxRepository>()
				.ProjectSettings
				.GetByKey(project.Id, KnownProjectSettingsKey.UseTitleBlockForParent);

			if(bool.TryParse(setting?.Value, out var useTitleBlock)  && useTitleBlock)
			{
				ed.WriteMessage(
					"\nWhitebox insertion is disabled because " +
					"the title block provides the parent designation.");
				return;
			}

			var prompt = new AcEd.PromptPointOptions("\nSpecify Whitebox insertion point: ");

			var firstPoint = ed.GetPoint(new AcEd.PromptPointOptions("\nSpecify Whitebox upper-left corner: "));
			if (firstPoint.Status != AcEd.PromptStatus.OK)
				return;
			
			var inserter = new WhiteboxBlockInserter(WhiteboxBlockPath);

			var anchorId = inserter.Insert(doc, firstPoint.Value);

			var secondOptions = new AcEd.PromptPointOptions("\nSpecify Whitebox lower-right corner: ")
			{
				UseBasePoint = true,
				BasePoint = firstPoint.Value
			};

			var secondPoint = ed.GetPoint(secondOptions);
			if (secondPoint.Status != AcEd.PromptStatus.OK)
				return;

			var boxInserter = new BoxInserter();

			var boundaryId = boxInserter.Insert(doc, anchorId, secondPoint.Value);

			var groupName = CadObjectGrouper.Group(doc.Database, anchorId, boundaryId);


			ed.WriteMessage($"\nWhitebox created and grouped as '{groupName}'.");
		}

		#endregion
	}
}
