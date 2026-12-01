using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Serialization;

namespace ELPROCAD.DataAccess.Models.PDSX.BlockGroups
{
	[Persistent("BlockGroups")]
	[OptimisticLocking(true)]
	internal sealed class BlockGroup : VersionedEntity, IBlockGroup
	{
		/// <summary>External catalogue identity; not an XPO association across databases.</summary>
		[Indexed]
		public Guid? EpcGroupId { get; set; }

		private string _code = string.Empty;

		[Size(32)]
		[Indexed(Unique = true)]
		public string Code
		{
			get => _code;
			set => _code = (value ?? string.Empty).Trim().ToUpperInvariant();
		}

		[Size(128)]
		public string Name { get; set; } = string.Empty;

		public bool Fixed { get; set; }

		[Size(SizeAttribute.Unlimited)]
		public string NativeNamesJson { get; set; } = "{}";

		[NonPersistent]
		public IReadOnlyDictionary<string, string> NativeNames =>
			new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
				BlockGroupJson.Read<Dictionary<string, string>>(NativeNamesJson));

		[Size(1024)]
		public string Description { get; set; } = string.Empty;

		public AnalysisBehavior AnalysisBehavior { get; set; } = AnalysisBehavior.Unspecified;

		public bool IsEnabled { get; set; } = true;
	}
}
