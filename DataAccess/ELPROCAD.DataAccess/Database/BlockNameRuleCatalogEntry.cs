using System.Runtime.Serialization;

namespace ELPROCAD.DataAccess.Database
{
	/// <summary>Settings copied from the bundled JSON catalogue into a new PDSX.</summary>
	[DataContract]
	internal sealed class BlockNameRuleCatalogEntry
	{
		[DataMember(IsRequired = true)]
		public string Name { get; set; } = string.Empty;

		[DataMember(IsRequired = true)]
		public string Pattern { get; set; } = string.Empty;

		[DataMember(IsRequired = true)]
		public int Priority { get; set; }

		[DataMember(IsRequired = true)]
		public string AnalysisBehavior { get; set; } = string.Empty;

		[DataMember(IsRequired = true)]
		public bool IsEnabled { get; set; }
	}
}
