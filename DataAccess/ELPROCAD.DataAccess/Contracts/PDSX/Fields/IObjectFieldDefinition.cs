namespace ELPROCAD.DataAccess.Contracts.PDSX.Fields
{
	/// <summary>
	/// Defines a configurable field for engineering objects in a project.
	/// </summary>
	public interface IObjectFieldDefinition : IEntity
	{
		Guid ProjectId { get; }

		/// <summary>Stable field key used by configuration and calculations.</summary>
		string Key { get; }

		string DisplayName { get; set; }
		ObjectFieldDataType DataType { get; set; }
		string? Unit { get; set; }

		/// <summary>Optional source attribute on a CAD symbol.</summary>
		string? CadAttributeTag { get; set; }

		int? LoadedVersion { get; }
	}
}
