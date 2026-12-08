using ELPROCAD.DataAccess.Repositories.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Repositories.PDSX.BlockNames;
using ELPROCAD.DataAccess.Repositories.PDSX.Classification;
using ELPROCAD.DataAccess.Repositories.PDSX.Documents;
using ELPROCAD.DataAccess.Repositories.PDSX.Fields;
using ELPROCAD.DataAccess.Repositories.PDSX.ProjectData;
using ELPROCAD.DataAccess.Repositories.PDSX.Settings;

namespace ELPROCAD.DataAccess.Repositories.PDSX
{
	/// <summary>
	/// Provides access to project configuration data.
	/// </summary>
	public interface IPdsxRepository
	{
		IMainClassRepository MainClass { get; }

		ISubClassRepository SubClass { get; }

		IProjectRepository Project { get; }

		IFileFormatRepository FileFormat { get; }

		IOpeningProgramRepository OpeningProgram { get; }

		IFileFormatProgramRepository FileFormatProgram { get; }

		IBlockGroupRepository BlockGroup { get; }

		IBlockNameRuleRepository BlockNameRule { get; }

		IProjectSettingsRepository ProjectSettings { get; }

		IObjectFieldDefinitionRepository ObjectFieldDefinition { get; }
	}
}
