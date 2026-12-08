namespace ELPROCAD.DataAccess.Contracts.MDBX.Fields
{
	/// <summary>
	/// Stores an engineering object's value for a field defined in PDSX.
	/// </summary>
	public interface IEngineeringObjectFieldValue : IEntity
	{
		Guid EngineeringObjectId { get; }
		Guid FieldDefinitionId { get; }
		string Value { get; set; }
		int? LoadedVersion { get; }
	}
}
