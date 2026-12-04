namespace ELPROCAD.APP.Core.Readers.Model
{
	/// <summary>
	/// Defines how the configured sources form one aspect.
	/// </summary>
	public sealed class ExtractionAspectRule
	{
		public string Aspect { get; }
		public ExtractionStructure Structure { get; }

		/// <summary>
		/// Gets the sources in the order specified by the profile.
		/// </summary>
		public IReadOnlyList<ExtractionAttributeSource> Sources { get; }

		internal ExtractionAspectRule(string aspect, ExtractionStructure structure, IReadOnlyList<ExtractionAttributeSource> sources) 
		{
			Aspect = aspect;
			Structure = structure;
			Sources = sources;
		}
	}
}
