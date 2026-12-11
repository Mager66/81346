using ELPROCAD.APP.Core.Readers.Model;

namespace ELPROCAD.APP.Core.AppModel.Validation
{
	/// <summary>
	/// Validates designation changes against the active extraction profile.
	/// </summary>
	public static class AttributeChangeValidator
	{
		public static IReadOnlyDictionary<TAspect, string> Validate<TAspect>(
			ExtractionProfile profile, IReadOnlyDictionary<TAspect, string> changes)
			where TAspect : struct, Enum
		{
			if (profile == null)
				throw new ArgumentNullException(nameof(profile));

			if (changes == null)
				throw new ArgumentNullException(nameof(changes));

			// TODO: Accept all changes until Extraction.json defines validation rules.
			return new Dictionary<TAspect, string>();
		}
	}
}
