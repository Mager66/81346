#if ARX_APP
using AcAp = Autodesk.AutoCAD.ApplicationServices;
using AcDb = Autodesk.AutoCAD.DatabaseServices;
#elif BRX_APP
using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
#endif

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	public sealed partial class AnalysisBlockImporter
	{
		/// <summary>Consumes the extractor's levels verbatim; never parses punctuation as hierarchy.</summary>
		private string[] ExtractLocationLevels(IReadOnlyList<(string Tag, string? Value)> attributes,
			IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>> enclosingWhiteboxes)
		{
			var result = _objektExtractor.Extract(attributes, enclosingWhiteboxes);

			if (!result.IsValid)
				throw new InvalidOperationException(string.Join(Environment.NewLine, result.Errors.Select(error => error.Message)));
			
			return result.Aspects
				.SingleOrDefault(aspect=>aspect.Kind == AspectKind.Location)
				?.Levels.ToArray()
				?? throw new InvalidOperationException("The symbol has no Location for object matching.");
		}

		/// <summary>
		/// Verifies the saved aspect paths and checks that the symbol still matches its snapshot.
		/// </summary>
		private void VerifyResolvedAspects(
			AcAp.Document doc,
			ImportBlock item,
			Guid objectId,
			ImportContext context,
			IReadOnlyDictionary<AspectKind, IReadOnlyDictionary<Guid, string[]>> currentAspectPaths)
		{
			var entity = _mdbx.EngineeringObject.GetById(objectId)
				?? throw new InvalidOperationException("The resolved engineering object no longer exists.");

			// Member paths were validated during resolution. An unchanged member
			// can follow a designation change applied by its main symbol.
			if (!item.IsMember)
			{
				foreach (var aspect in item.Aspects.Where(aspect => aspect.Levels.Count > 0))
				{
					var store = context.AspectStores[aspect.Kind];
					var currentPaths = currentAspectPaths[aspect.Kind];

					var expected = RebaseAspectPath(aspect.Levels, context.OriginalAspectPaths[aspect.Kind], currentPaths);

					var assigned = ReadAssignedAspectPath(entity, store, currentPaths);

					if (!SamePath(expected, assigned))
						throw new InvalidOperationException($"The saved {aspect.Kind} path differs from the analyzed symbol.");
				}
			}

			using var tr = doc.Database.TransactionManager.StartOpenCloseTransaction();

			if(!MatchesCapturedAspectAttributes(tr, item))
				throw new InvalidOperationException("The symbol's aspect attributes changed during analysis. Analyze again.");
		}

		private bool MatchesCapturedAspectAttributes(AcDb.Transaction transaction, ImportBlock item)
		{
			var block = transaction.GetObject(item.Block.ObjectId, AcDb.OpenMode.ForRead) as AcDb.BlockReference;
			if (block == null) 
				return false;

			var tags = _extractionProfile.AspectRules
				.Where(rule => string.Equals(
					rule.Aspect, nameof(AspectKind.Location), StringComparison.OrdinalIgnoreCase))
				.SelectMany(rule => rule.Sources)
				.Where(source => source.Scope == ExtractionSourceScope.Symbol)
				.Select(source => _extractionProfile.AttributeMappings[source.Role])
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.ToArray();

			var current = new List<AcDb.AttributeReference>();
			foreach (AcDb.ObjectId id in block.AttributeCollection)
			{
				if (id.IsErased || !id.IsValid) continue;
				if (transaction.GetObject(id, AcDb.OpenMode.ForRead) is AcDb.AttributeReference attribute &&
					tags.Contains(attribute.Tag, StringComparer.OrdinalIgnoreCase))
					current.Add(attribute);
			}

			foreach (var tag in tags)
			{
				var captured = item.Block.GetAttribute(tag);				

				var matches = current.Where(x => string.Equals(x.Tag, tag, StringComparison.OrdinalIgnoreCase)).ToArray();

				if (captured == null && matches.Length == 0)
					continue;
				
				if (captured == null || matches.Length != 1 || matches[0].ObjectId != captured.ObjectId ||
					!string.Equals(matches[0].TextString, captured.Value, StringComparison.Ordinal)) 
					return false;
			}
			return true;
		}
	}
}
