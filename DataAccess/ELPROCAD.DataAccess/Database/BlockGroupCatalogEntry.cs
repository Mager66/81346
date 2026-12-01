using System.Runtime.Serialization;

namespace ELPROCAD.DataAccess.Database
{
	/// <summary>One source group. Source identities must remain stable across catalogue revisions.</summary>
	[DataContract]
	internal sealed class BlockGroupCatalogEntry
	{
		[DataMember(IsRequired = true)]
		public Guid EpcGroupId { get; set; }

		[DataMember(IsRequired = true)]
		public string Code { get; set; } = string.Empty;

		[DataMember(IsRequired = true)]
		public string Name { get; set; } = string.Empty;

		[DataMember(IsRequired = true)]
		public Dictionary<string, string> NativeNames { get; set; } = new();

		[DataMember(IsRequired = true)]
		public bool Fixed { get; set; }

		[DataMember(IsRequired = true)]
		public string AnalysisBehavior { get; set; } = string.Empty;
	}
}
