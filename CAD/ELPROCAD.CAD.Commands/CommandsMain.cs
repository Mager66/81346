using ELPROCAD.CAD.Commands.Analysis;
using ELPROCAD.CAD.Commands.Insertion;
using ELPROCAD.CAD.Commands.Utils;
using ELPROCAD.CAD.Data.Analysis;
using ELPROCAD.CAD.Data.Model.Tests;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.CAD.Library.Analysis.TitleBlocks;
using ELPROCAD.CAD.Library.AppModel.Names;
using ELPROCAD.DataAccess.Repositories.PDSX;
using Microsoft.Extensions.DependencyInjection;
using System.IO;
using ELPROCAD.CAD.Views.UI.ChangeAttribute.Implementation;
using ELPROCAD.APP.Core;
using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Library.Analysis.Error;
using Teigha.DatabaseServices;
using System.Runtime.InteropServices;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.APP.Core.AppModel.Commands;
using Bricscad.Global;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.CAD.Views.Delegates;
using System.Text.Json;
using ELPROCAD.CAD.Library.CadEntity;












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
		private readonly ExtractionProfile _extractionProfile;

		const string projectDirectory = @"C:\LEA\81346\TestProject\AnalysisTest";
		private const string WhiteboxBlockPath = @"C:\LEA\81346\CadBlocks\81346\Whitebox.dwg";


		public void Initialize()
		{
			AcAp.Application.DocumentManager.MdiActiveDocument.Editor.WriteMessage("Hej Svejs");
			AcAp.Application.DocumentManager.DocumentBecameCurrent += DocumentManager_DocumentBecameCurrent;
			AcAp.Application.DocumentManager.DocumentToBeDeactivated += DocumentManager_DocumentToBeDeactivated;
			ConnectToDb();
		}

		private void DocumentManager_DocumentToBeDeactivated(object sender, AcAp.DocumentCollectionEventArgs e)
		{
			// Clear errors before leaving
			DrawErrorMarkers.Clear();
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
			AcAp.Application.DocumentManager.DocumentToBeDeactivated += DocumentManager_DocumentToBeDeactivated;
			// Clear error markers on close
			DrawErrorMarkers.Clear();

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

			var services = new ServiceCollection();
			services.AddElprocadCore();
			services.AddAnalysisDataAccess(dbPath);

			var provider = services.BuildServiceProvider();

			try
			{
				// Load the project profile before publishing the service provider.
				_ = provider.GetRequiredService<ExtractionProfile>();
			}
			catch
			{
				provider.Dispose();
				throw;
			}

			_serviceProvider = provider;			
		}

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

		[AcTrx.CommandMethod("ELP_INSERT_WHITEBOX", AcTrx.CommandFlags.Modal | AcTrx.CommandFlags.NoHistory)]
		public static void InsertWhitebox()
		{
			var services = _serviceProvider ?? throw new InvalidOperationException("Database access has not been initialized.");

			var doc = AcAp.Application.DocumentManager.MdiActiveDocument;
			if (doc == null)
				return;

			var ed = doc.Editor;
			var pdsx = services.GetRequiredService<IPdsxRepository>();
			var projects = pdsx.Project.GetAll();

			if (projects.Count != 1)
			{
				ed.WriteMessage("\nExactly one project is required.");
				return;
			}

			var setting = pdsx.ProjectSettings.GetByKey(projects[0].Id, KnownProjectSettingsKey.UseTitleBlockForParent);

			if (bool.TryParse(setting?.Value, out var useTitleBlock) && useTitleBlock)
			{
				ed.WriteMessage("\nWhitebox insertion is disabled because the title block provides the parent designation.");
				return;
			}

			var firstPoint = ed.GetPoint(new AcEd.PromptPointOptions("\nSpecify Whitebox upper-left corner: "));
			if (firstPoint.Status != AcEd.PromptStatus.OK)
				return;

			var profile = services.GetRequiredService<ExtractionProfile>();
			var inserter = new WhiteboxBlockInserter(WhiteboxBlockPath, profile.WhiteboxAnchorBlockName);
			var anchorId = inserter.Insert(doc, firstPoint.Value);

			if (anchorId.IsNull)
				return;

			AcDb.ObjectId? boundaryId = null;
			string? groupName = null;
			var accepted = false;

			try
			{
				boundaryId = new BoxInserter().Insert(doc, anchorId);

				if (boundaryId.HasValue)
				{
					groupName = CadObjectGrouper.Group(doc.Database, anchorId, boundaryId.Value);
					accepted = EditBlockAttributes(services, doc.Database, anchorId, profile);
				}
			}
			finally
			{
				if (!accepted && boundaryId.HasValue)
				{
					CadObjectGrouper.RemoveInsertedObjects(
						doc.Database, groupName, anchorId, boundaryId.Value);
				}
				else if (!accepted)
				{
					// Canceling the boundary jig leaves only the newly inserted anchor.
					using var transaction = doc.Database.TransactionManager.StartTransaction();
					var anchor = (AcDb.BlockReference)transaction.GetObject(anchorId, AcDb.OpenMode.ForWrite);
					anchor.Erase();
					transaction.Commit();
				}
			}

			if (!accepted)
			{
				ed.WriteMessage("\nBox insertion cancelled.");
				return;
			}

			ed.WriteMessage($"\nWhitebox created and grouped as '{groupName}'.");
		}

		[AcTrx.CommandMethod("ELP_ATTEDIT", AcTrx.CommandFlags.UsePickSet)]
		public static void ELP_LaunchAttEditDialog()
		{
			var doc = AcAp.Application.DocumentManager.MdiActiveDocument;
			if (doc == null)
				return;

			var ed = doc.Editor;
			var selection = ed.SelectImplied();

			if (selection.Value == null || selection.Value.Count != 1)
				return;

			var database = doc.Database;
			var blockId = selection.Value.GetObjectIds()[0];
			string blockName;			

			using (var tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
			{
				if (tr.GetObject(blockId, AcDb.OpenMode.ForRead) is not AcDb.BlockReference block)
					return;

				// Use the original definition name for dynamic blocks.
				var definitionId = block.IsDynamicBlock
					? block.DynamicBlockTableRecord
					: block.BlockTableRecord;

				var definition = (AcDb.BlockTableRecord)tr.GetObject(
					definitionId, AcDb.OpenMode.ForRead);

				blockName = definition.Name;
			}

			if (!blockName.StartsWith("EPCB", StringComparison.OrdinalIgnoreCase))
			{
				// Pass the same block to the native attribute editor.
				ed.SetImpliedSelection(new[] { blockId });
				doc.SendStringToExecute("_.ATTEDIT ", true, false, false);
				return;
			}

			var services = _serviceProvider ?? throw new InvalidOperationException("The ELPROCAD services have not been initialized.");

			var pdsx = services.GetRequiredService<IPdsxRepository>();
			var mdbx = services.GetRequiredService<IMdbxRepository>();
			var profile = services.GetRequiredService<ExtractionProfile>();

			var projectId = pdsx.Project.GetAll().Single().Id;

			var path = Path.GetFullPath(doc.Name);
			var name = Path.GetFileName(path);

			Guid? documentId = null;
			var blockIdInDb = EngineeringObjectLink.Read(database, blockId);
			if (blockIdInDb is Guid engineeringObjId)
			{
				var blockHandle = blockId.Handle.Value;

				foreach(var link in mdbx.CadSymbolLink.GetByObjectId(engineeringObjId))
				{
					if (link.IsDetached || link.BlockHandle != blockHandle)
						continue;

					// A copied block can carry the original object's XData.
					// Confirm that the link belongs to the drawing open in CAD.
					var linkedDocument = mdbx.Document.GetById(link.DocumentId);

					if (linkedDocument == null || linkedDocument.ProjectId != projectId || !string.Equals(linkedDocument.Path, path, StringComparison.OrdinalIgnoreCase))
						continue;

					documentId = link.DocumentId;
					break;
				}

			}

			if (documentId == null)
			{
				// Find the existing MDBX document using the same project and path as sheet import.
				var document = mdbx.Document.GetAll().SingleOrDefault(candidate =>
					candidate.ProjectId == projectId &&
					string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase) &&
					string.Equals(candidate.Path, path, StringComparison.OrdinalIgnoreCase));

				if (document == null)
				{
					ed.WriteMessage("\nThe drawing is not registered in MDBX. Analyze the sheet first.");
					return;
				}

				documentId = document.Id;
			}


			EditBlockAttributes(services, database, blockId, profile, documentId);
		}

		#endregion

		/// <summary>
		/// Opens the attribute editor with the block's current aspect designations.
		/// </summary>
		private static bool EditBlockAttributes(IServiceProvider services, AcDb.Database database, AcDb.ObjectId blockId, ExtractionProfile profile, Guid? documentId = null)
		{
			var extractor = services.GetRequiredService<IObjectExtractor>();
			var commandsFactory = services.GetRequiredService<ICommandsFactory>();
			var visibleTags = new HashSet<string>(
				profile.PresentationAttributes,
				StringComparer.OrdinalIgnoreCase);

			const double gridTolerance = 0.001;
			var enclosingWhiteboxes = WhiteboxContextReader.ReadForBlock(
				database, blockId, profile.WhiteboxAnchorBlockName, gridTolerance);

			var currentDesignations = AttributeEditor.ReadCurrentDesignations(
				database, blockId, extractor, profile.Separator, enclosingWhiteboxes);

			var mdbx = services.GetRequiredService<IMdbxRepository>();

			SaveAttributeChanges saveChanges = null;

			if (documentId is Guid registeredDocumentId)
			{
				var symbolLink = mdbx.CadSymbolLink.GetByBlock(registeredDocumentId, blockId.Handle.Value)
				?? throw new InvalidOperationException("The block has no registered symbol link in MDBX.");


				saveChanges = editedLocalValues =>
				{				

					if (editedLocalValues.Count == 0)
						return editedLocalValues;

					// Start with the approved MDBX snapshot and preserve all other values.
					var storedValues = string.IsNullOrWhiteSpace(symbolLink.DesignationValuesJson)
						? null
						: JsonSerializer.Deserialize<Dictionary<string, string>>(symbolLink.DesignationValuesJson);

					var approvedValues = storedValues == null
						? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
						: new Dictionary<string, string>(storedValues, StringComparer.OrdinalIgnoreCase);

					// Merge only the local values changed through the dialog.
					foreach (var edit in editedLocalValues)
						approvedValues[edit.Key] = edit.Value;

					var result = mdbx.CadSymbolLink.SaveDesignationValues(symbolLink, approvedValues);
					if (!result.IsValid)
						return null;

					// Reload the same registered symbol link after saving.
					var savedLink = mdbx.CadSymbolLink.GetByBlock(symbolLink.DocumentId, symbolLink.BlockHandle);
					var savedJson = savedLink?.DesignationValuesJson;

					if (string.IsNullOrWhiteSpace(savedJson))
						return null;

					var savedValues = JsonSerializer.Deserialize<Dictionary<string, string>>(savedJson);
					if (savedValues == null)
						return null;

					var persistedValues = new Dictionary<string, string>(
						savedValues, StringComparer.OrdinalIgnoreCase);
					var readBack = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

					// Return only the edited tags, with their values read from MDBX.
					foreach (var edit in editedLocalValues)
					{
						if (!persistedValues.TryGetValue(edit.Key, out var savedValue) ||
							!string.Equals(savedValue, edit.Value, StringComparison.Ordinal))
						{
							return null;
						}

						readBack.Add(edit.Key, savedValue);
					}
					AcAp.Application.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
	$"\nELP: CadSymbolLink={savedLink?.Id}, DocumentId={symbolLink.DocumentId}, " +
	$"Handle={symbolLink.BlockHandle:X}, " +
	$"Read back: {string.Join(", ", readBack.Select(entry => $"{entry.Key}='{entry.Value}'"))}");
					return readBack;
				};
			}

			return AttributeEditor.Edit(
				database, blockId, visibleTags, extractor, profile, commandsFactory,  enclosingWhiteboxes, saveChanges, currentDesignations);
		}
	}
}
