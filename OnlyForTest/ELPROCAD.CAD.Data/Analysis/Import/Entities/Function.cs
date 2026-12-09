using ELPROCAD.CAD.Data.Analysis.Import.Aspects;
using ELPROCAD.DataAccess.Repositories.MDBX.Aspects;

namespace ELPROCAD.CAD.Data.Analysis.Import.Entities
{
	/// <summary>
	/// Connects the Function repository and the object's FunctionId to the shared aspect logic.
	/// </summary>
	internal sealed class Function
	{
		private readonly IFunctionRepository _repository;
		private readonly AspectPathResolver _pathResolver;

		internal Function(IFunctionRepository repository, AspectPathResolver pathResolver)
		{
			_repository = repository ?? throw new ArgumentNullException(nameof(repository));
			_pathResolver = pathResolver ?? throw new ArgumentNullException(nameof(pathResolver));
		}

		/// <summary>
		/// Connects Function paths to the object's FunctionId.
		/// </summary>
		internal AspectStore CreateStore()
		{
			return new AspectStore(
				readPaths: projectId => AspectPathHandler.ReadPaths(_repository.GetByProjectId(projectId)),
				getNodeId: entity => entity.FunctionId,
				resolveOrCreateNodeId: (projectId, levels)=>AspectPathResolver.ResolveOrCreateNodeId(
					projectId,
					levels,
					_repository.GetByProjectId,
					_repository.Create),
				assignNodeId: (entity, nodeId) => entity.FunctionId = nodeId);
		}
	}
}
