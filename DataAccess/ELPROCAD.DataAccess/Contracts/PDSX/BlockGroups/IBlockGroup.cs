namespace ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups
{
	/// <summary>A project-local copy of a block-name group, independent of terminal geometry.</summary>
	public interface IBlockGroup : IEntity
	{
		/// <summary>Identity in the ELPROCAD source catalogue; null for a project-created group.</summary>
		Guid? EpcGroupId { get; }
		string Code { get; set; }
		string Name { get; set; }

		/// <summary>Localized display names; the primary name is English.</summary>
		IReadOnlyDictionary<string, string> NativeNames { get; }

		/// <summary>Locks the code and names, but not the analysis behavior.</summary>
		bool Fixed { get; }

		string Description { get; set; }
		AnalysisBehavior AnalysisBehavior { get; set; }
		bool IsEnabled { get; set; }
		int? LoadedVersion { get; }
	}
}
