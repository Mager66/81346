using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockNames;

namespace ELPROCAD.DataAccess.Models.PDSX.BlockNames
{
	[Persistent("BlockNameRules")]
	[OptimisticLocking(true)]
	internal sealed class BlockNameRule : VersionedEntity, IBlockNameRule
	{
		[Size(128)]
		public string Name { get; set; } = string.Empty;

		private string _pattern = string.Empty;

		[Size(128)]
		public string Pattern
		{
			get => _pattern;
			set => _pattern = (value ?? string.Empty).Trim().ToUpperInvariant();
		}

		public int Priority { get; set; }
		public AnalysisBehavior AnalysisBehavior { get; set; }
		public bool IsEnabled { get; set; } = true;
	}
}
