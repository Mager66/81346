using ELPROCAD.DataAccess.Models.PDSX.Documents;
using ELPROCAD.DataAccess.Repositories.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Repositories.PDSX.BlockNames;
using ELPROCAD.DataAccess.Repositories.PDSX.Classification;
using ELPROCAD.DataAccess.Repositories.PDSX.Documents;
using ELPROCAD.DataAccess.Repositories.PDSX.Fields;
using ELPROCAD.DataAccess.Repositories.PDSX.ProjectData;
using ELPROCAD.DataAccess.Repositories.PDSX.Settings;

namespace ELPROCAD.DataAccess.Repositories.PDSX
{
	internal sealed class PdsxRepository : IPdsxRepository
	{
		public IMainClassRepository MainClass { get; }

		public ISubClassRepository SubClass { get; }

		public IProjectRepository Project { get; }

		public IFileFormatRepository FileFormat { get; }

		public IOpeningProgramRepository OpeningProgram { get; }

		public IFileFormatProgramRepository FileFormatProgram { get; }
		public IBlockGroupRepository BlockGroup { get; }

		public IBlockNameRuleRepository BlockNameRule { get; }

		public IProjectSettingsRepository ProjectSettings { get; }

		public IObjectFieldDefinitionRepository ObjectFieldDefinition { get; }

		internal PdsxRepository(IMainClassRepository mainClass, ISubClassRepository subClass, IProjectRepository project, IFileFormatRepository fileFormat, IOpeningProgramRepository openingProgram, IFileFormatProgramRepository fileFormatProgram, IBlockGroupRepository blockGroup, IBlockNameRuleRepository blockNameRule,
			IProjectSettingsRepository projectSettings, IObjectFieldDefinitionRepository objectFieldDefinition)
		{
			MainClass = mainClass ?? throw new ArgumentNullException(nameof(mainClass));
			SubClass = subClass ?? throw new ArgumentNullException(nameof(subClass));
			Project = project ?? throw new ArgumentNullException(nameof(project));
			FileFormat = fileFormat ?? throw new ArgumentNullException(nameof(fileFormat));
			OpeningProgram = openingProgram ?? throw new ArgumentNullException(nameof(openingProgram));
			FileFormatProgram = fileFormatProgram ?? throw new ArgumentNullException(nameof(fileFormatProgram));
			BlockGroup = blockGroup ?? throw new ArgumentNullException(nameof(blockGroup));
			BlockNameRule = blockNameRule ?? throw new ArgumentNullException(nameof(blockNameRule));
			ProjectSettings = projectSettings ?? throw new ArgumentNullException(nameof(projectSettings));
			ObjectFieldDefinition = objectFieldDefinition ?? throw new ArgumentNullException(nameof(objectFieldDefinition));
		}		
	}
}
