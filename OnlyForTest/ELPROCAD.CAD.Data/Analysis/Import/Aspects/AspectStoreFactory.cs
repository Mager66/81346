using ELPROCAD.CAD.Data.Analysis.Import.Entities;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.DataAccess.Repositories.MDBX;

namespace ELPROCAD.CAD.Data.Analysis.Import.Aspects
{
	/// <summary>
	/// Connects each supported aspect to its repository, path resolver,
	/// and engineering object membership.
	/// </summary>
	internal sealed class AspectStoreFactory
	{
		private readonly Location _location;
		private readonly Function _function;
		private readonly Product _product;

		internal AspectStoreFactory(Location location, Function function, Product product)
		{
			_location = location ?? throw new ArgumentNullException(nameof(location));
			_function = function ?? throw new ArgumentNullException(nameof(function));
			_product = product ?? throw new ArgumentNullException(nameof(product));
		}

		/// <summary>
		/// Registers each aspect with the store provided by its own implementation.
		/// </summary>
		internal Dictionary<AspectKind, AspectStore> CreateAspectStores() => new()
		{
			[AspectKind.Location] = _location.CreateStore(),
			[AspectKind.Function] = _function.CreateStore(),
			[AspectKind.Product] = _product.CreateStore()
		};
	}
}
