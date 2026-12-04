namespace ELPROCAD.APP.Core.Readers.Model
{
	public sealed class ExtractionProfile
	{
		public string DrawStandard { get; }
		public string ProfileId { get; }
		public string Separator { get; }
		public IReadOnlyDictionary<string, string> AttributeMappings { get; }
		public IReadOnlyList<string> PresentationAttributes { get; }

		public IReadOnlyList<ExtractionAspectRule> AspectRules { get; }

		internal ExtractionProfile(string drawStandard, string profileId, string separator,
			IReadOnlyDictionary<string, string> attributeMappings, IReadOnlyList<string> presentationAttributes,
			IReadOnlyList<ExtractionAspectRule> aspectRules)
		{
			DrawStandard = drawStandard;
			ProfileId = profileId;
			Separator = separator;
			AttributeMappings = attributeMappings;
			PresentationAttributes = presentationAttributes;
			AspectRules = aspectRules;
		}
	}
}
