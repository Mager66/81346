using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.PDSX.Settings;

namespace ELPROCAD.DataAccess.Models.PDSX.Settings
{
	/// <inheritdoc/>
	[Persistent("ProjectSettings")]
	[OptimisticLocking(true)]
	internal sealed class ProjectSetting : VersionedEntity, IProjectSetting
	{
		/// <inheritdoc/>
		public Guid ProjectId { get; set; }

		/// <inheritdoc/>
		public string Key { get; set; } = string.Empty;

		/// <inheritdoc/>
		public string Value { get; set; } = string.Empty;

		/// <inheritdoc/>
		public string Description { get; set; } = string.Empty;
	}
}
