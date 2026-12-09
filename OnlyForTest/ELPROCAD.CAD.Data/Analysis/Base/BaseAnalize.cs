using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.DataAccess.Repositories.PDSX;

namespace ELPROCAD.CAD.Data.Analysis.Base
{
	/// <summary>
	/// Provides repository access for analysis steps that work with project
	/// configuration and the engineering model.
	/// </summary>
	internal abstract class BaseAnalize
	{
		/// <summary>
		/// Reads project configuration from PDSX.
		/// </summary>
		protected IPdsxRepository Pdsx { get; }

		/// <summary>
		/// Reads and writes analyzed engineering data in MDBX.
		/// </summary>
		protected IMdbxRepository Mdbx {  get; }


		// Retained for compatibility; per-block copy state lives in ImportBlock.
		internal Guid? CopiedObjectId { get; set; }

		internal BaseAnalize(IPdsxRepository pdsx, IMdbxRepository mdbx)
		{
			Pdsx = pdsx ?? throw new ArgumentNullException(nameof(pdsx));
			Mdbx = mdbx ?? throw new ArgumentNullException(nameof(mdbx));
		}
	}
}
