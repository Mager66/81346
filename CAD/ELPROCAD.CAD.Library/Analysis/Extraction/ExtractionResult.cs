namespace ELPROCAD.CAD.Library.Analysis.Extraction
{
	internal sealed class ExtractionResult : IObjectExtractionResult
	{
		public bool IsValid => Errors.Count == 0;
		public IReadOnlyList<IExtractedAspect> Aspects { get; }
		public IReadOnlyList<(string AttributeTag, string Message)> Errors { get; }

		internal ExtractionResult(IEnumerable<IExtractedAspect> aspects, IEnumerable<(string AttributeTag, string Message)> errors)
		{
			Aspects = Array.AsReadOnly(aspects.ToArray());
			Errors = Array.AsReadOnly(errors.ToArray());
		}		
	}
}
