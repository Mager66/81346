using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.ProjectExplorer.UIs.ProjectExplorerWindow.View;

namespace ELPROCAD.ProjectExplorer.Services
{
	public static class ProjectExplorerLoader
	{
		public static void Load(ProjectExplorerWindow window, IMdbxRepository mdbx,	Guid projectId, IReadOnlyList<string> activeAspects)
		{
			var reader = new ProjectExplorerReader(mdbx, projectId, activeAspects);
			window.DataContext = reader.CreateViewModel();
		}
	}
}
