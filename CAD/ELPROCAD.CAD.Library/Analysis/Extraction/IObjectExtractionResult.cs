namespace ELPROCAD.CAD.Library.Analysis.Extraction
{
	public interface IObjectExtractionResult
	{
		bool IsValid { get; }
		/// <summary>No aspects are returned when any extraction error exists.</summary>
		IReadOnlyList<IExtractedAspect> Aspects { get; }
		IReadOnlyList<(string AttributeTag, string Message)> Errors { get; }
	}
}
