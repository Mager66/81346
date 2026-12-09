using ELPROCAD.CAD.Data.Analysis.Import.Aspects;
using ELPROCAD.DataAccess.Repositories.MDBX.Aspects;

namespace ELPROCAD.CAD.Data.Analysis.Import.Entities
{
	/// <summary>
	/// Connects the Product repository and the object's ProductId to the shared aspect logic.
	/// </summary>
	internal sealed class Product
	{
		private readonly IProductRepository _repository;
		private readonly AspectPathResolver _pathResolver;

		internal Product(IProductRepository repository, AspectPathResolver pathResolver)
		{
			_repository = repository ?? throw new ArgumentNullException(nameof(repository));
			_pathResolver = pathResolver ?? throw new ArgumentNullException(nameof(pathResolver));
		}

		/// <summary>
		/// Connects Product paths to the object's ProductId.
		/// </summary>
		internal AspectStore CreateStore()
		{
			return new AspectStore(
				readPaths: projectId => AspectPathHandler.ReadPaths(_repository.GetByProjectId(projectId)),
				getNodeId: entity => entity.ProductId,
				resolveOrCreateNodeId: (projectId, levels) => AspectPathResolver.ResolveOrCreateNodeId(
					projectId,
					levels,
					_repository.GetByProjectId,
					_repository.Create),
				assignNodeId: (entity, nodeId) => entity.ProductId = nodeId);
		}
	}
}
