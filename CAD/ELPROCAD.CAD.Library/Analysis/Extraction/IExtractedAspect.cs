namespace ELPROCAD.CAD.Library.Analysis.Extraction
{
	public interface IExtractedAspect
	{
		AspectKind Kind { get; }
		AspectStructure Structure { get; }
		/// <summary>Flat results contain exactly one level; consumers must not split it.</summary>
		IReadOnlyList<string> Levels { get; }
	}

	public enum AspectKind
	{
		PowerFunction, ControlFunction, TopographicStructure, Location, Function, Product
	}

	public enum AspectStructure { Flat, Hierarchical }
}
