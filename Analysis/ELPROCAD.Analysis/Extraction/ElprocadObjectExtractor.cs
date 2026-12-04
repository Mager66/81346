namespace ELPROCAD.Analysis.Extraction
{
	/// <summary>ELPROCAD extraction uses symbol attributes only; no boundary context is consulted.</summary>
	internal sealed class ElprocadObjectExtractor : IElprocadObjectExtractor
	{
		private readonly string _drawStandard;
		private readonly IReadOnlyDictionary<string,string> _attributes;
		private readonly string _separator;

		internal ElprocadObjectExtractor(string profileId, string drawStandard, IReadOnlyDictionary<string,string> attributes, string separator)
		{
			ProfileId = profileId;
			_drawStandard = drawStandard;
			_attributes = attributes;
			_separator = separator;
		}

		public string ProfileId { get; }
		public string PlacementAttributeTag => _placementTag;
		public string DesignationAttributeTag => _designationTag;

		public IObjectExtractionResult Extract(IEnumerable<(string Tag, string? Value)> attributes)
		{
			if (attributes == null) throw new ArgumentNullException(nameof(attributes));
			var values = attributes.ToArray();
			var errors = new List<(string AttributeTag, string Message)>();
			var placement = ReadRequired(_placementTag);
			var designation = ReadRequired(_designationTag);
			if (errors.Count > 0) return new ExtractionResult(Array.Empty<IExtractedAspect>(), errors);

			return new ExtractionResult(new IExtractedAspect[]
			{
				new ExtractedAspect(placement + _separator + designation)
			}, errors);

			string ReadRequired(string tag)
			{
				var matches = values.Where(x => string.Equals(x.Tag, tag, StringComparison.OrdinalIgnoreCase)).ToArray();
				if (matches.Length > 1)
				{
					errors.Add((tag, $"Attribute '{tag}' occurs more than once on the symbol."));
					return string.Empty;
				}
				var value = matches.Length == 1 ? matches[0].Value?.Trim() : null;
				if (string.IsNullOrEmpty(value))
				{
					errors.Add((tag, $"Attribute '{tag}' requires a value."));
					return string.Empty;
				}
				// Values are preserved as flat text; punctuation never creates additional levels.
				return value!;
			}
		}
	}	
}
