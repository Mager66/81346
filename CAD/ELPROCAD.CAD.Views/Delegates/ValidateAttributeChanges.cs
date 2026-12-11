using ELPROCAD.CAD.Library.Analysis.Extraction;

namespace ELPROCAD.CAD.Views.Delegates
{
	/// <summary>
	/// Validates changed designations and returns errors keyed by aspect.
	/// </summary>
	internal delegate IReadOnlyDictionary<AspectKind, string> ValidateAttributeChanges(IReadOnlyDictionary<AspectKind, string> changes);
}
