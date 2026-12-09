using ELPROCAD.DataAccess.Analysis.BlockNames;
using ELPROCAD.DataAccess.Repositories.PDSX;

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	/// <summary>
	/// Builds block name classifiers from the project's block groups and name rules.
	/// </summary>
	internal sealed class BlockClassifierFactory
	{
		private readonly IPdsxRepository _pdsx;

		internal BlockClassifierFactory(IPdsxRepository pdsx)
		{
			_pdsx = pdsx ?? throw new ArgumentNullException(nameof(pdsx));
		}

		/// <summary>
		/// Reads the project catalogue once so the classifier can be reused
		/// for every block in the operation.
		/// </summary>
		internal IBlockNameClassifier CreateBlockClassifier()
		{
			return BlockNameClassification.Create(
				_pdsx.BlockGroup.GetAll(),
				_pdsx.BlockNameRule.GetAll());
		}
	}
}
