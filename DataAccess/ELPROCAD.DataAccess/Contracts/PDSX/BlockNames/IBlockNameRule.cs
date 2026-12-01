using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;

namespace ELPROCAD.DataAccess.Contracts.PDSX.BlockNames
{
	/// <summary>A project-local analysis rule matching a complete block name.</summary>
	public interface IBlockNameRule : IEntity
	{
		string Name { get; set; }

		/// <summary>Case-insensitive pattern: '?' matches one character and '*' matches zero or more.</summary>
		string Pattern { get; set; }

		/// <summary>Higher values take precedence. Equal winning priorities are ambiguous.</summary>
		int Priority { get; set; }

		AnalysisBehavior AnalysisBehavior { get; set; }
		bool IsEnabled { get; set; }
		int? LoadedVersion { get; }
	}
}
