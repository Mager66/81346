using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Data.Analysis.Import.Aspects;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.Analysis.TitleBlocks;
using ELPROCAD.CAD.Library.CadEntity;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.DataAccess.Repositories.PDSX;


#if ARX_APP
using AcAp = Autodesk.AutoCAD.ApplicationServices;
using AcDb = Autodesk.AutoCAD.DatabaseServices;
#elif BRX_APP || PROGECAD_APP
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
#endif

namespace ELPROCAD.CAD.Data.Analysis.Import.Reference
{
	/// <summary>
	/// Updates reference text for registered CAD symbols on the selected sheet.
	/// </summary>
	internal sealed class CrossReference
	{
		private readonly IPdsxRepository _pdsx;
		private readonly IMdbxRepository _mdbx;
		private readonly ExtractionProfile _extractionProfile;
		private readonly BlockClassifierFactory _blockClassifierFactory;
		private readonly AspectStoreFactory _aspectStoreFactory;
		private readonly IObjectExtractor _objectExtractor;

		internal CrossReference(IPdsxRepository pdsx, IMdbxRepository mdbx, ExtractionProfile extractionProfile,
			BlockClassifierFactory blockClassifierFactory, AspectStoreFactory aspectStoreFactory, IObjectExtractor objectExtractor)
		{
			_pdsx = pdsx ?? throw new ArgumentNullException(nameof(pdsx));
			_mdbx = mdbx ?? throw new ArgumentNullException(nameof(mdbx));
			_extractionProfile = extractionProfile ?? throw new ArgumentNullException(nameof(extractionProfile));
			_blockClassifierFactory = blockClassifierFactory ?? throw new ArgumentNullException(nameof(_blockClassifierFactory));
			_aspectStoreFactory = aspectStoreFactory ?? throw new ArgumentNullException(nameof(aspectStoreFactory));
			_objectExtractor = objectExtractor ?? throw new ArgumentNullException(nameof(objectExtractor));
		}

		/// <summary>
		/// Verifies the live symbols against their stored analysis before writing reference text.
		/// </summary>
		public (int Updated, int Unchanged, IReadOnlyList<string> Errors) UpdateReferenceContacts(
			AcAp.Document doc,
			AcDb.ObjectId titleBlockId,
			IReadOnlyDictionary<AcDb.ObjectId, IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>>> whiteBoxesByBlock)
		{
			if (doc == null)
				throw new ArgumentNullException(nameof(doc));

			if (!Path.IsPathRooted(doc.Name))
				throw new InvalidOperationException("Save the drawing before updating references.");

			var project = _pdsx.Project.GetAll().Single();
			var drawingPath = Path.GetFullPath(doc.Name);
			var document = _mdbx.Document.GetAll().SingleOrDefault(candidate =>
				candidate.ProjectId == project.Id &&
				string.Equals(Path.GetFullPath(candidate.Path), drawingPath, StringComparison.OrdinalIgnoreCase))
				?? throw new InvalidOperationException("Analyze this document before updating references.");

			using var documentLock = doc.LockDocument();
			TitleBlockInfo selectedTitle;
			AcDb.ObjectId spaceId;

			using (var tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
			{
				var title = tr.GetObject(titleBlockId, AcDb.OpenMode.ForRead) as AcDb.BlockReference
					?? throw new InvalidOperationException("Select a title block first.");

				selectedTitle = new TitleBlockReader().ReadSelected(tr, titleBlockId);
				spaceId = title.OwnerId;
			}

			var sheet = _mdbx.Sheet.GetByDocumentId(document.Id).SingleOrDefault(candidate =>
				string.Equals(candidate.SheetNo, selectedTitle.SheetNo, StringComparison.OrdinalIgnoreCase))
				?? throw new InvalidOperationException("Analyze the selected sheet before updating references.");

			var formatter = new ReferenceTextFormatter();
			var errors = new List<string>();
			var updated = 0;
			var unchanged = 0;

			var mappings = _extractionProfile.AttributeMappings;
			if (!mappings.TryGetValue("ReferenceText", out var referenceTag))
				throw new InvalidOperationException("The profile has no ReferenceText mapping.");

			// Load the classifier and aspect paths once for the selected sheet.
			var classifier = _blockClassifierFactory.CreateBlockClassifier();
			var aspectStores = _aspectStoreFactory.CreateAspectStores();
			var currentPaths = aspectStores.ToDictionary(
				entry => entry.Key,
				entry => entry.Value.ReadPaths(project.Id));

			foreach (var link in _mdbx.CadSymbolLink.GetBySheetId(sheet.Id))
			{
				var reference = _mdbx.CadSymbolLink.GetReferenceContact(link.Id);
				var designation = reference?.Designation ?? "<unread>";

				try
				{
					var id = doc.Database.GetObjectId(false, new AcDb.Handle(link.BlockHandle), 0);
					if (id.IsNull || !id.IsValid || id.IsErased)
						throw new InvalidOperationException("The reference symbol is missing. Analyze the sheet again.");

					using var tr = doc.Database.TransactionManager.StartTransaction();

					var block = tr.GetObject(id, AcDb.OpenMode.ForRead) as AcDb.BlockReference
						?? throw new InvalidOperationException("The handle no longer identifies a block.");

					if (block.OwnerId != spaceId || !selectedTitle.IncludesLayer(block.Layer))
						throw new InvalidOperationException("The reference symbol has moved to another sheet. Analyze again.");

					var definitionId = block.IsDynamicBlock
						? block.DynamicBlockTableRecord
						: block.BlockTableRecord;
					var definition = (AcDb.BlockTableRecord)tr.GetObject(definitionId, AcDb.OpenMode.ForRead);

					var attributes = new Dictionary<string, AcDb.AttributeReference>(StringComparer.OrdinalIgnoreCase);

					foreach (AcDb.ObjectId attributeId in block.AttributeCollection)
					{
						if (!attributeId.IsValid || attributeId.IsErased)
							continue;

						if (tr.GetObject(attributeId, AcDb.OpenMode.ForRead) is not AcDb.AttributeReference attribute)
							continue;

						if (attributes.ContainsKey(attribute.Tag))
							throw new InvalidOperationException($"Duplicate attribute '{attribute.Tag}'.");

						attributes.Add(attribute.Tag, attribute);
					}

					string ReadRoleValue(string role) =>
						mappings.TryGetValue(role, out var tag) &&
						attributes.TryGetValue(tag, out var attribute)
							? attribute.TextString
							: string.Empty;

					if (reference != null)
						designation = ReadRoleValue("ContactReferenceDesignation");

					if (!attributes.TryGetValue(referenceTag, out var xref))
					{
						// Physical symbols without a reference text attribute have nothing to update.
						if (reference == null)
							continue;

						throw new InvalidOperationException(
							$"The reference symbol has no writable '{referenceTag}' attribute.");
					}

					var drawingObjectId = EngineeringObjectLink.Read(doc.Database, id);
					if (drawingObjectId != link.EngineeringObjectId)
					{
						throw new InvalidOperationException(
							$"Object GUID in drawing: {drawingObjectId?.ToString("D") ?? "<missing>"}. " +
							$"Object GUID in MDBX: {link.EngineeringObjectId:D}. Analyze this sheet again.");
					}

					var behavior = classifier.Resolve(definition.Name);

					if ((behavior != AnalysisBehavior.PhysicalMember &&
						 behavior != AnalysisBehavior.EngineeringObject &&
						 behavior != AnalysisBehavior.ContactReference) ||
						(behavior == AnalysisBehavior.ContactReference) != (reference != null))
					{
						throw new InvalidOperationException("The symbol role has changed. Analyze again.");
					}

					var placement = ReadRoleValue("Location");

					if (reference != null &&
						(!string.Equals(definition.Name, reference.BlockName, StringComparison.OrdinalIgnoreCase) ||
						 designation != reference.Designation ||
						 placement != reference.Placement))
					{
						throw new InvalidOperationException(
							"The reference symbol differs from its stored analysis. Analyze again.");
					}

					var currentSlots = TerminalImportRules.Read(
							attributes.Values.Select(attribute => (attribute.Tag, attribute.TextString)),
							reference != null)
						.ToDictionary(slot => slot.Tag, slot => slot.Designation, StringComparer.OrdinalIgnoreCase);

					Dictionary<string, string> storedSlots;

					if (reference != null)
					{
						storedSlots = _mdbx.CadSymbolLink.GetReferenceTerminals(link.Id)
							.ToDictionary(slot => slot.Tag, slot => slot.Value, StringComparer.OrdinalIgnoreCase);
					}
					else
					{
						var catalog = _mdbx.CadSymbolLink.GetObjectTerminals(link.EngineeringObjectId)
							.ToDictionary(terminal => terminal.Id);

						storedSlots = _mdbx.CadSymbolLink.GetTerminals(link.Id)
							.ToDictionary(
								slot => slot.Tag,
								slot => catalog[slot.EngineeringObjectTerminalId].Designation,
								StringComparer.OrdinalIgnoreCase);

						if (storedSlots.Count == 0 && currentSlots.Count == 0)
							continue;

						var entity = _mdbx.EngineeringObject.GetById(link.EngineeringObjectId)
							?? throw new InvalidOperationException("The engineering object no longer exists.");

						if (entity.ProjectId != project.Id || entity.IsMarkedForDeletion)
							throw new InvalidOperationException("The engineering object is no longer active in this project.");

						// Extract the live designation using this symbol's own Whitebox context.
						var enclosingWhiteboxes = whiteBoxesByBlock.TryGetValue(id, out var boxes)
							? boxes
							: Array.Empty<IReadOnlyList<(string Tag, string? Value)>>();

						var extraction = _objectExtractor.Extract(
							attributes.Values.Select(attribute => (attribute.Tag, (string?)attribute.TextString)).ToArray(),
							enclosingWhiteboxes);

						if (!extraction.IsValid)
						{
							throw new InvalidOperationException(string.Join(
								Environment.NewLine,
								extraction.Errors.Select(error => error.Message)));
						}

						foreach (var aspect in extraction.Aspects)
						{
							// An empty member aspect supplies no criterion for checking its master.
							if (behavior == AnalysisBehavior.PhysicalMember && aspect.Levels.Count == 0)
								continue;

							if (!aspectStores.TryGetValue(aspect.Kind, out var store))
								throw new InvalidOperationException($"Aspect '{aspect.Kind}' has no registered store.");

							var assignedPath = AspectStore.ReadAssignedAspectPath(
								entity, store, currentPaths[aspect.Kind]);

							if (!AspectPathHandler.SamePath(aspect.Levels, assignedPath))
							{
								throw new InvalidOperationException(
									$"The symbol's {aspect.Kind} path differs from the database. Analyze again.");
							}
						}
					}

					if (currentSlots.Count != storedSlots.Count ||
						storedSlots.Any(slot =>
							!currentSlots.TryGetValue(slot.Key, out var value) || value != slot.Value))
					{
						throw new InvalidOperationException("Reference terminal values have changed. Analyze again.");
					}

					var targets = _mdbx.CadSymbolLink.GetReferenceTargets(link.Id);
					var text = formatter.Format(document.Id, targets);

					if (xref.TextString == text)
					{
						unchanged++;
						continue;
					}

					// An unused contact has no targets, so clear any obsolete reference text.
					xref.UpgradeOpen();
					xref.TextString = text;
					tr.Commit();
					updated++;
				}
				catch (Exception exception)
				{
					errors.Add($"Block {link.BlockHandle:X}, designation='{designation}': {exception.Message}");
				}
			}

			return (updated, unchanged, errors.AsReadOnly());
		}
	}
}
