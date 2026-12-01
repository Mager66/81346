namespace ELPROCAD.DataAccess.Contracts.PDSX.Settings
{
	/// <summary>
	/// Defines one project-specific setting used during CAD analysis or presentation.
	/// </summary>
	public interface IProjectSetting : IEntity
	{
		/// <summary>
		/// Gets or sets the project that owns this setting.
		/// </summary>
		Guid ProjectId { get; set; }

		/// <summary>
		/// Gets or sets the unique setting key within the project.
		/// </summary>
		string Key { get; set; }

		/// <summary>
		/// Gets or sets the setting value stored as text.
		/// </summary>
		string Value { get; set; }

		/// <summary>
		/// Gets or sets the human-readable setting description.
		/// </summary>
		string Description { get; set; }

		/// <summary>
		/// Gets the version captured when this projectsetting was loaded or saved.
		/// </summary>
		int? LoadedVersion { get; }
	}
}
