using ELPROCAD.DataAccess.Analysis.BlockNames;

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	public sealed partial class AnalysisBlockImporter
	{
		/// <summary>Read project settings once per operation, never once per CAD block.</summary>
		private IBlockNameClassifier CreateBlockClassifier() =>
			BlockNameClassification.Create(
				_pdsx.BlockGroup.GetAll(),
				_pdsx.BlockNameRule.GetAll());
	}
}
