using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Data.Analysis.Import.Aspects;
using ELPROCAD.CAD.Library.Analysis.Sheets;
using ELPROCAD.CAD.Library.CadEntity;
using ELPROCAD.DataAccess.Repositories.MDBX;

#if ARX_APP
using AcAp = Autodesk.AutoCAD.ApplicationServices;
#elif BRX_APP
using AcAp = Bricscad.ApplicationServices;
#endif

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	internal sealed class Terminals
	{
		private readonly IMdbxRepository _mdbx;
		private readonly ExtractionProfile _extractionProfile;
		private readonly AspectAttributeSnapshot _aspectAttributeSnapshot;

		internal Terminals(IMdbxRepository mdbx, ExtractionProfile extractionProfile)
		{
			_mdbx = mdbx ?? throw new ArgumentNullException(nameof(mdbx));
			_extractionProfile = extractionProfile ?? throw new ArgumentNullException(nameof(extractionProfile));
			_aspectAttributeSnapshot = new AspectAttributeSnapshot(_extractionProfile);
		}

		/// <summary>
		/// Reads attribute values, including terminals without a wire or geometric definition.
		/// </summary>
		internal static IReadOnlyList<(string Tag, string Designation)> ReadTerminalAttributes(CadBlock block, bool isReferenceContact)
		{
			if (block.Attributes == null)
				throw new InvalidOperationException("Block attributes have not been loaded.");

			return TerminalImportRules.Read(
				block.Attributes.Select(x => (x.Tag, x.Value)),
				isReferenceContact);
		}

		/// <summary>
		/// Rejects terminal conflicts before any location or object changes are made.
		/// </summary>
		internal void ValidateTerminalPresentations(AcAp.Document doc, ImportContext context)
		{
			var inputs = context.Items.ToDictionary(x => x.Block.ObjectId.ToString());
			var presentations = new List<TerminalImportRules.Presentation>();
			var objectIds = new HashSet<Guid>();

			foreach (var item in context.Items)
			{
				var objectId = FindTerminalObject(item, context);

				if (objectId.HasValue)
					objectIds.Add(objectId.Value);

				presentations.Add(new TerminalImportRules.Presentation
				{
					Key = item.Block.ObjectId.ToString(),
					ObjectKey = objectId.HasValue ? objectId.Value.ToString("D") :
						"path:" + string.Join("", item.RequestedLevels.Select(x => x.Length + ":" + x.ToUpperInvariant())),
					RegisteredLinkId = item.RegisteredLink?.Id,
					Terminals = item.IsReferenceContact
					? Array.Empty<(string Tag, string Designation)>()
					: item.Terminals
				});
			}

			// Ignore obsolete physical mappings on reference symbols in this analysis.
			var referenceLinks = new HashSet<Guid>(
				context.Items
					.Where(x => x.IsReferenceContact && x.RegisteredLink != null)
					.Select(x => x.RegisteredLink!.Id));

			var claims = ReadTerminalOccupancy(objectIds)
				.Where(x => !referenceLinks.Contains(x.LinkId))
				.ToList();

			var storedClaims = claims.ToArray();

			// Bootstrap existing registered symbols whose terminal records have not yet been imported.
			// Only an unchanged, active presentation can establish an original claim.
			foreach (var presentation in presentations)
			{
				var item = inputs[presentation.Key];

				if (item.IsReferenceContact ||
					item.RegisteredLink == null ||
					item.RegisteredLink.IsDetached ||
					item.OriginalXDataId != item.RegisteredLink.EngineeringObjectId ||
					!AspectPathHandler.SamePath(item.RequestedLevels, item.OriginalLevels))
					continue;

				foreach (var terminal in item.Terminals)
				{
					if (!storedClaims.Any(x => x.ObjectKey == presentation.ObjectKey &&
						string.Equals(x.Designation, terminal.Designation, StringComparison.OrdinalIgnoreCase)))
					{
						claims.Add(new TerminalImportRules.Occupancy
						{
							ObjectKey = presentation.ObjectKey,
							LinkId = item.RegisteredLink.Id,
							Designation = terminal.Designation
						});
					}
				}
			}

			var terminalErrors = TerminalImportRules.Check(presentations, claims);
			var invalidSymbols = new HashSet<string>(terminalErrors.Select(x => x.Key));

			foreach (var error in terminalErrors)
			{
				var item = inputs[error.Key];
				if (context.FailedBlocks.Contains(item.Block.ObjectId)) continue;
				var message = error.Message;
				try
				{
					if (error.ExistingLinkId.HasValue &&
						ClearConfirmedCopyLink(doc, context, item, error.ExistingLinkId.Value, invalidSymbols))
						message += " The copied symbol's object GUID was cleared. Correct its designation or terminal values and analyze again.";
				}
				catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
				{
					message += " The object GUID was not cleared: " + ex.Message;
				}
				context.Fail(item.Block.ObjectId, message);
			}
		}

		private static Guid? FindTerminalObject(ImportBlock item, ImportContext context)
		{
			if (item.LinkedObjectId.HasValue) return item.LinkedObjectId;
			foreach (var location in context.OriginalLocations.Values)
				if (AspectPathHandler.SamePath(item.RequestedLevels, context.OriginalPaths[location.Id]))
					return location.RepresentedByObjectId;
			return null;
		}

		private List<TerminalImportRules.Occupancy> ReadTerminalOccupancy(IEnumerable<Guid> objectIds)
		{
			var claims = new List<TerminalImportRules.Occupancy>();
			foreach (var objectId in objectIds)
			{
				var terminals = _mdbx.CadSymbolLink.GetObjectTerminals(objectId).ToDictionary(x => x.Id);
				foreach (var link in _mdbx.CadSymbolLink.GetByObjectId(objectId).Where(x => !x.IsDetached))
					foreach (var slot in _mdbx.CadSymbolLink.GetTerminals(link.Id))
					{
						if (!terminals.TryGetValue(slot.EngineeringObjectTerminalId, out var terminal))
							throw new InvalidOperationException($"Symbol link '{link.Id}' references a missing object terminal.");
						claims.Add(new TerminalImportRules.Occupancy
						{
							ObjectKey = objectId.ToString("D"),
							LinkId = link.Id,
							Designation = terminal.Designation
						});
					}
			}
			return claims;
		}

		/// <summary>
		/// Clears a copy's inherited object ID only when its original can be verified.
		/// </summary>
		private bool ClearConfirmedCopyLink(AcAp.Document doc, ImportContext context, ImportBlock copy,	Guid originalLinkId, ISet<string> invalidSymbols)
		{
			if (copy.RegisteredLink != null || copy.OriginalXDataId is not Guid inheritedObjectId)
				return false;

			var original = context.Items.SingleOrDefault(item => item.RegisteredLink?.Id == originalLinkId);
			if (original == null)
				return false;

			// The original must have an active link and pass terminal validation.
			var originalLink = original.RegisteredLink;
			var originalBlockId = original.Block.ObjectId;

			if (originalLink == null || originalLink.IsDetached ||
				invalidSymbols.Contains(originalBlockId.ToString()))
			{
				return false;
			}

			// The original and the copy must be distinct blocks with the same object ID.
			var copyBlockId = copy.Block.ObjectId;

			if (originalBlockId == copyBlockId ||
				originalLink.EngineeringObjectId != inheritedObjectId ||
				original.OriginalXDataId != inheritedObjectId)
			{
				return false;
			}

			var originalPaths = original.Aspects.ToDictionary(aspect => aspect.Kind, aspect => aspect.Levels);
			var copyPaths = copy.Aspects.ToDictionary(aspect => aspect.Kind, aspect => aspect.Levels);

			// Both symbols must supply the same aspects and at least one non-empty path.
			if (originalPaths.Count != copyPaths.Count ||
				!originalPaths.Values.Any(path => path.Count > 0))
			{
				return false;
			}

			foreach (var aspect in originalPaths)
			{
				// The original must still match its stored path for this aspect.
				if (!original.OriginalAspectPaths.TryGetValue(aspect.Key, out var storedPath) ||
					!AspectPathHandler.SamePath(storedPath, aspect.Value))
				{
					return false;
				}

				// The copy must request the same complete path for this aspect.
				if (!copyPaths.TryGetValue(aspect.Key, out var copyPath) ||
					!AspectPathHandler.SamePath(aspect.Value, copyPath))
				{
					return false;
				}
			}

			// The two symbols must share at least one terminal designation.
			var sharesTerminal = original.Terminals
				.Select(terminal => terminal.Designation)
				.Intersect(
					copy.Terminals.Select(terminal => terminal.Designation),
					StringComparer.OrdinalIgnoreCase)
				.Any();

			if (!sharesTerminal)
				return false;

			// Verify the live original and both attribute snapshots before clearing XData.
			if (EngineeringObjectLink.Read(doc.Database, originalBlockId) != inheritedObjectId)
				return false;

			using (var transaction = doc.Database.TransactionManager.StartOpenCloseTransaction())
			{
				if (!_aspectAttributeSnapshot.MatchesCapturedAspectAttributes(transaction, original) ||
					!_aspectAttributeSnapshot.MatchesCapturedAspectAttributes(transaction, copy))
				{
					return false;
				}
			}

			EngineeringObjectLink.ClearExpected(doc.Database, copyBlockId, inheritedObjectId);
			return true;
		}

		/// <summary>
		/// Saves a new link and its terminal mappings in one database commit.
		/// </summary>
		internal void SaveSymbolTerminals(ImportContext context, ImportBlock item, Guid objectId, SheetAnalysisData analysis)
		{
			var point = item.Block.Position;
			var grid = analysis.GetGridCoordinate(point);

			(double X, double Y, double Z, string? Column, string? Row) position = (point.X, point.Y, point.Z, grid?.X, grid?.Y);

			var existing = _mdbx.CadSymbolLink.GetByBlock(context.Document.Id, item.Block.ObjectId.Handle.Value);

			Guid? destinationSheetId = null;

			if (existing != null)
			{
				if (existing.EngineeringObjectId != objectId)
					throw new InvalidOperationException("The symbol link belongs to another object.");

				if (existing.SheetId != context.Sheet.Id)
				{
					if (item.RegisteredLink?.Id != existing.Id ||
						item.RegisteredLink?.LoadedVersion != existing.LoadedVersion ||
						item.OriginalXDataId != objectId)
					{
						throw new InvalidOperationException(
							"The existing symbol link could not be verified for the sheet move.");
					}

					destinationSheetId = context.Sheet.Id;
				}
			}

			//if (existing != null && (existing.EngineeringObjectId != objectId || existing.SheetId != context.Sheet.Id))
			//	throw new InvalidOperationException("The symbol link belongs to another object or sheet.");

			if (item.IsReferenceContact)
			{
				var designation = item.Attribute?.Value
					?? throw new InvalidOperationException("The contact reference has no designation attribute.");

				var placement = _extractionProfile.AttributeMappings.TryGetValue("Location", out var placementTag)
					? item.Block.GetAttribute(placementTag)?.Value ?? string.Empty
					: string.Empty;

				var referenceText = _extractionProfile.AttributeMappings.TryGetValue("ReferenceText", out var referenceTag)
					? item.Block.GetAttribute(referenceTag)?.Value ?? string.Empty
					: string.Empty;

				var result = existing == null
					? _mdbx.CadSymbolLink.CreateReferenceContact(
						context.Document.Id,
						context.Sheet.Id,
						item.Block.ObjectId.Handle.Value,
						objectId,
						item.Block.BlockName,
						designation,
						placement,
						referenceText,
						item.Terminals,
						position)
					: _mdbx.CadSymbolLink.ReplaceReferenceContact(
						existing,
						item.Block.BlockName,
						designation,
						placement,
						referenceText,
						item.Terminals,
						position,
						destinationSheetId: destinationSheetId);

				RepositoryResult.Require(result);
				return;
			}
			if (existing == null)
			{
				RepositoryResult.Require(_mdbx.CadSymbolLink.CreateWithTerminals(context.Document.Id, context.Sheet.Id,
					item.Block.ObjectId.Handle.Value, objectId, item.Terminals, position));
				return;
			}

			if (existing.IsDetached)
			{
				var validation = _mdbx.CadSymbolLink.Reattach(existing);

				if (!validation.IsValid)
					throw new InvalidOperationException(string.Join(Environment.NewLine,
						validation.Errors.Select(x => x.ErrorMessage).Distinct()));

				existing = _mdbx.CadSymbolLink.GetByBlock(context.Document.Id, item.Block.ObjectId.Handle.Value)
					?? throw new InvalidOperationException("The reattached symbol link no longer exists.");
			}
			RepositoryResult.Require(_mdbx.CadSymbolLink.ReplaceTerminals(existing, item.Terminals, position, destinationSheetId: destinationSheetId));
		}
	}
}
