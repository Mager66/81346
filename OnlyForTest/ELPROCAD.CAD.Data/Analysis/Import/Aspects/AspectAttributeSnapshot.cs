using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Library.Analysis.Extraction;

#if ARX_APP
using AcDb = Autodesk.AutoCAD.DatabaseServices;
#elif BRX_APP
using AcDb = Teigha.DatabaseServices;
#endif

namespace ELPROCAD.CAD.Data.Analysis.Import.Aspects
{
	/// <summary>
	/// Checks whether a symbol's aspect attributes still match the analysis snapshot.
	/// </summary>
	internal class AspectAttributeSnapshot
	{
		private readonly HashSet<string> _symbolTags;

		internal AspectAttributeSnapshot(ExtractionProfile extractionProfile) 
		{
			if (extractionProfile == null)
				throw new ArgumentNullException(nameof(extractionProfile));

			// Track the attributes supplied by the symbol for every configured aspect.
			_symbolTags = new HashSet<string>(
				extractionProfile.AspectRules
					.SelectMany(rule => rule.Sources)
					.Where(source => source.Scope == ExtractionSourceScope.Symbol)
					.Select(source => extractionProfile.AttributeMappings[source.Role]),
				StringComparer.OrdinalIgnoreCase);
		}

		/// <summary>
		/// Verifies that each tracked attribute has the same object ID and raw text.
		/// A tracked tag may be absent from both the snapshot and the live symbol.
		/// </summary>
		internal bool MatchesCapturedAspectAttributes(AcDb.Transaction transaction, ImportBlock item)
		{
			var blockId = item.Block.ObjectId;
			var capturedAttributes = item.Block.Attributes;

			if (capturedAttributes == null || !blockId.IsValid || blockId.IsErased)
				return false;

			if (transaction.GetObject(blockId, AcDb.OpenMode.ForRead) is not AcDb.BlockReference block)
				return false;

			var capturedByTag = capturedAttributes.ToLookup(
				attribute => attribute.Tag, StringComparer.OrdinalIgnoreCase);

			var currentByTag = new Dictionary<string, AcDb.AttributeReference>(
				StringComparer.OrdinalIgnoreCase);

			foreach (AcDb.ObjectId id in block.AttributeCollection)
			{
				if (id.IsErased || !id.IsValid) 
					continue;

				if (transaction.GetObject(id, AcDb.OpenMode.ForRead) is not AcDb.AttributeReference attribute || !_symbolTags.Contains(attribute.Tag))				
					continue;

				// Duplicate tags make the live attribute identity ambiguous.
				if (currentByTag.ContainsKey(attribute.Tag))
					return false;

				currentByTag.Add(attribute.Tag, attribute);
			}

			foreach (var tag in _symbolTags)
			{
				var captured = capturedByTag[tag].ToArray();

				if (!currentByTag.TryGetValue(tag, out var current))
				{
					if (captured.Length != 0)
						return false;

					continue;
				}

				if (captured.Length != 1 ||
					captured[0].ObjectId != current.ObjectId ||
					!string.Equals(captured[0].Value, current.TextString, StringComparison.Ordinal))
				{
					return false;
				}
			}
			return true;
		}
	}
}
