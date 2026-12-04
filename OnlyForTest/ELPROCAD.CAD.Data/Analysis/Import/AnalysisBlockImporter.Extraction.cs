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
		/// ELPROCAD retains its separate placement and designation attributes.
		/// Verify the live values instead of writing the combined database designation into BET1.
		/// </summary>
		private void VerifyLocationAttributes(AcAp.Document doc, ImportBlock item, IReadOnlyList<string> levels)
		{
			if (!SamePath(item.RequestedLevels, levels))
				throw new InvalidOperationException("The stored Location differs from the extracted symbol designation. Analyze again.");
			using var transaction = doc.Database.TransactionManager.StartOpenCloseTransaction();
			if (!MatchesCapturedLocation(transaction, item))
				throw new InvalidOperationException("The placement or designation attributes changed during analysis. Analyze again.");
		}

		private bool MatchesCapturedLocation(AcDb.Transaction transaction, ImportBlock item)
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
