namespace ELPROCAD.APP.Core.AppModel.Names
{
	/// <summary>
	/// Defines recognized project setting keys.
	/// </summary>
	public static class KnownProjectSettingsKey
	{
		/// <summary>
		/// Controls whether the title block provides the project's parent designation.
		/// </summary>
		public const string UseTitleBlockForParent = nameof(UseTitleBlockForParent);

		/// <summary>
		/// Identifies the standard governing the project's designations and structures.
		/// The CAD application uses this value to look up the matching
		/// <c>drawStandard</c> entry in <c>Extraction.json</c>.
		/// </summary>
		public const string ProjectStandard = nameof(ProjectStandard);

		/// <summary>
		/// Identifies the project setting that controls which aspects ProjectExplorer displays.
		/// </summary>
		public const string ActiveAspects = nameof(ActiveAspects);
	}
}
