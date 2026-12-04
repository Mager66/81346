namespace ELPROCAD.CAD.Library.Analysis.Extraction
{
	/// <summary>
	/// Extracts aspects from a symbol and its enclosing Whiteboxes.
	/// </summary>
	public interface IObjectExtractor
	{
		/// <param name="symbolAttributes">The attributes on the symbol.</param>
		/// <param name="enclosingWhiteboxes">
		/// The attributes of each enclosing Whitebox, ordered from outermost to innermost.
		/// </param>
		IObjectExtractionResult Extract(
			IReadOnlyList<(string Tag, string? Value)> symbolAttributes,
			IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>> enclosingWhiteboxes);
	}
}
