namespace ELPROCAD.CAD.Library.Analysis.Extraction
{
	internal sealed class ExtractedAspect : IExtractedAspect
	{
		public AspectKind Kind { get; }
		public AspectStructure Structure { get; }
		public IReadOnlyList<string> Levels { get; }

		internal ExtractedAspect(AspectKind kind, AspectStructure structure, IEnumerable<string> levels)
		{
			Kind = kind;
			Structure = structure;
			Levels = Array.AsReadOnly(levels.ToArray());
		}	
	}
}
