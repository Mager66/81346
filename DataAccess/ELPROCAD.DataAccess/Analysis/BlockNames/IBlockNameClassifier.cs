using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;

namespace ELPROCAD.DataAccess.Analysis.BlockNames
{
	public interface IBlockNameClassifier
	{
		/// <summary>Resolves variants first, then the EPCB group. Unknown names return Unspecified.</summary>
		AnalysisBehavior Resolve(string blockName);
	}
}
