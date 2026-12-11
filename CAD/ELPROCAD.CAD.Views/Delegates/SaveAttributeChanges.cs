using ELPROCAD.CAD.Library.Analysis.Extraction;

namespace ELPROCAD.CAD.Views.Delegates
{
	/// <summary>
	/// Saves changed CAD attribute values and returns the values read back from MDBX.
	/// </summary>
	public delegate IReadOnlyDictionary<string, string>? SaveAttributeChanges(IReadOnlyDictionary<string, string> changes);

	/// <summary>
	/// Applies edited aspect designations from the dialog.
	/// </summary>
	internal delegate bool ApplyAspectChanges(IReadOnlyDictionary<AspectKind, string> changes);
}
