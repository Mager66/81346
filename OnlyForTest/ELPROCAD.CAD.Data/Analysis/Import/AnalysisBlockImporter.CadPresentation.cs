using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.CAD.Library.CadEntity;
using ELPROCAD.DataAccess.Contracts.MDBX.Aspects;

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
		private int UpdateCadPresentations(AcAp.Document doc, ImportContext context, IReadOnlyDictionary<Guid, ILocation> finalLocations, SheetAnalysisData analysis)
		{
			var processedBlocks = 0;
			var currentAspectPaths = context.AspectStores.ToDictionary(entry => entry.Key, entry => entry.Value.ReadPaths(context.ProjectId)); 

			// Release obsolete physical mappings on reference symbols first.
			foreach (var item in context.Items.OrderByDescending(x => x.IsReferenceContact))
			{
				if(context.MissingMasterBlocks.Contains(item.Block.ObjectId))
				{
					try
					{
						WriteMissingMasterMarker(doc, item);
						context.Fail(item.Block.ObjectId, "No master symbol matches the full aspect designation.");
					}
					catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
					{
						context.Fail(item.Block.ObjectId, exception.Message);
					}

					continue;
				}

				if (context.FailedBlocks.Contains(item.Block.ObjectId) || !context.ResolvedObjects.TryGetValue(item.Block.ObjectId, out var objectId))
					continue;

				try
				{
					VerifyResolvedAspects(doc, item, objectId, context, currentAspectPaths);

					SaveSymbolTerminals(context, item, objectId, analysis);

					if (item.RegisteredLink == null)
					{
						var savedLink = _mdbx.CadSymbolLink.GetByBlock(
							context.Document.Id, item.Block.ObjectId.Handle.Value)
							?? throw new InvalidOperationException("The saved symbol link could not be found.");

						if (savedLink.DesignationValuesJson == null)
						{
							var designationTags = new HashSet<string>(
								_extractionProfile.AspectRules
									.SelectMany(rule => rule.Sources)
									.Where(source => source.Scope == APP.Core.Readers.Model.ExtractionSourceScope.Symbol)
									.Select(source => _extractionProfile.AttributeMappings[source.Role]),
								StringComparer.OrdinalIgnoreCase);

							if (item.IsReferenceContact &&
								_extractionProfile.AttributeMappings.TryGetValue(
									"ContactReferenceDesignation", out var referenceTag))
							{
								designationTags.Add(referenceTag);
							}

							var attributes = item.Block.Attributes
								?? throw new InvalidOperationException("Block attributes have not been loaded.");

							var rawValues = attributes
								.Where(attribute => designationTags.Contains(attribute.Tag))
								.ToDictionary(
									attribute => attribute.Tag,
									attribute => attribute.Value,
									StringComparer.OrdinalIgnoreCase);

							var validation = _mdbx.CadSymbolLink.SaveDesignationValues(savedLink, rawValues);

							if (!validation.IsValid)
							{
								throw new InvalidOperationException(string.Join(
									Environment.NewLine,
									validation.Errors.Select(error => error.ErrorMessage)));
							}
						}
					}

					// Replace inherited XData only when the resolved object has a different GUID.
					if (item.CopiedObjectId.HasValue &&	item.CopiedObjectId.Value != objectId)
					{
						EngineeringObjectLink.ReassignCopy(
							doc.Database,
							item.Block.ObjectId,
							item.CopiedObjectId.Value,
							objectId);
					}
					else
					{
						EngineeringObjectLink.Write(
							doc.Database,
							item.Block.ObjectId,
							objectId);
					}

					processedBlocks++;
				}
				catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
				{
					context.Fail(item.Block.ObjectId, exception.Message);
				}
			}

			return processedBlocks;
		}
		private int ReconcileSymbolLinks(AcAp.Document doc, ImportContext context)
		{
			var reconciliation = _symbolLinkReconciler.Reconcile(doc.Database,
				context.Document.Id, context.Sheet.Id);
			// Missing CAD objects have no usable ObjectId; their handles remain in the messages.
			foreach (var message in reconciliation.Errors)
				context.Errors.Add((AcDb.ObjectId.Null, message));
			return reconciliation.RemovedLinks;
		}

		private void WriteMissingMasterMarker(AcAp.Document doc, ImportBlock item)
		{
			if (!_extractionProfile.AttributeMappings.TryGetValue("ReferenceText", out var tag))
				throw new InvalidOperationException("The profile has no ReferenceText mapping.");

			var captured = item.Block.GetAttribute(tag)
				?? throw new InvalidOperationException(
					$"No master symbol matches the full aspect designation. Attribute '{tag}' is missing.");

			using var transaction = doc.Database.TransactionManager.StartTransaction();

			var attribute = (AcDb.AttributeReference)transaction.GetObject(
				captured.ObjectId, AcDb.OpenMode.ForWrite);

			attribute.TextString = "!";
			transaction.Commit();
		}
	}
}

