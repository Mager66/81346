using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.PDSX.Fields;

namespace ELPROCAD.DataAccess.Models.PDSX.Fields
{
	[Persistent("ObjectFieldDefinitions")]
	[OptimisticLocking(true)]
	internal sealed class ObjectFieldDefinition : VersionedEntity, IObjectFieldDefinition
	{
		[Indexed(nameof(Key), Unique = true)]
		public Guid ProjectId { get; set; }

		[Size(64)]
		public string Key { get; set; } = string.Empty;

		[Size(128)]
		public string DisplayName { get; set; } = string.Empty;

		public ObjectFieldDataType DataType { get; set; }

		[Size(32)]
		public string? Unit { get; set; }

		[Size(64)]
		public string? CadAttributeTag { get; set; }
	}
}
