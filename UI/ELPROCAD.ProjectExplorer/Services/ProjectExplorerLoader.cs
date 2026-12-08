using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.DataAccess.Repositories.PDSX;
using ELPROCAD.ProjectExplorer.UIs.ProjectExplorerWindow.View;

namespace ELPROCAD.ProjectExplorer.Services
{
	public static class ProjectExplorerLoader
	{
		public static void Load(ProjectExplorerWindow window, IPdsxRepository pdsx, IMdbxRepository mdbx, Guid projectId, IReadOnlyList<string> activeAspects)
		{
			var definitions = pdsx.ObjectFieldDefinition.GetAll(projectId);
			var reader = new ProjectExplorerReader(mdbx, projectId, activeAspects, definitions);
			window.DataContext = reader.CreateViewModel();
		}
	}
}
