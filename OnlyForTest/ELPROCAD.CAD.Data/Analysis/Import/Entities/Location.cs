using ELPROCAD.CAD.Data.Analysis.Import.Aspects;
using ELPROCAD.DataAccess.Repositories.MDBX.Aspects;

namespace ELPROCAD.CAD.Data.Analysis.Import.Entities
{
	/// <summary>
	/// Connects the Location repository and the object's LocationId to the shared aspect logic.
	/// </summary>
	internal sealed class Location
	{
		private readonly ILocationRepository _repository;
		private readonly AspectPathResolver _pathResolver;

		internal Location(ILocationRepository repository, AspectPathResolver pathResolver)
		{
			_repository = repository ?? throw new ArgumentNullException(nameof(repository));
			_pathResolver = pathResolver ?? throw new ArgumentNullException(nameof(pathResolver));
		}

		/// <summary>
		/// Connects Location paths to the object's LocationId.
		/// </summary>
		internal AspectStore CreateStore()
		{
			return new AspectStore(
				readPaths: projectId => AspectPathHandler.ReadPaths(_repository.GetByProjectId(projectId)),
				getNodeId: entity => entity.LocationId,
				resolveOrCreateNodeId: (projectId, levels) => AspectPathResolver.ResolveOrCreateNodeId(
					projectId,
					levels,
					_repository.GetByProjectId,
					_repository.Create),
				assignNodeId: (entity, nodeId) => entity.LocationId = nodeId);
		}
	}
}
