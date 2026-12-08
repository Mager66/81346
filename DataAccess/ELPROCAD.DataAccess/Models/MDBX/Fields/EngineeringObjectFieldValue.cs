using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.MDBX.Fields;

namespace ELPROCAD.DataAccess.Models.MDBX.Fields
{
	[Persistent("EngineeringObjectFieldValues")]
	[OptimisticLocking(true)]
	internal sealed class EngineeringObjectFieldValue : VersionedEntity, IEngineeringObjectFieldValue
	{
		[Indexed(nameof(FieldDefinitionId), Unique = true)]
		public Guid EngineeringObjectId { get; set; }

		/// <summary>References a field definition stored in PDSX.</summary>
		public Guid FieldDefinitionId { get; set; }

		[Size(SizeAttribute.Unlimited)]
		public string Value { get; set; } = string.Empty;
	}
}
