using ELPROCAD.APP.Core.AppModel.Configuration;
using ELPROCAD.APP.Core.Readers;
using Microsoft.Extensions.DependencyInjection;

namespace ELPROCAD.APP.Core
{
	public static class CoreBootstrap
	{
		public static IServiceCollection AddElprocadCore(this IServiceCollection services)
		{
			services.AddSingleton<IExtractionProfileReader>(_ => new ExtractProfiles());
			return services;
		}
	}
}
