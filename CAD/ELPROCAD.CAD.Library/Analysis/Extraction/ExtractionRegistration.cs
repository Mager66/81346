using ELPROCAD.APP.Core.Readers.Model;
using Microsoft.Extensions.DependencyInjection;

namespace ELPROCAD.CAD.Library.Analysis.Extraction
{
	public static class ExtractionRegistration
	{
		public static IServiceCollection AddObjectExtraction(this IServiceCollection services)
		{
			services.AddSingleton<IObjectExtractor>(provider =>
				new ObjectExtractor(provider.GetRequiredService<ExtractionProfile>()));

			return services;
		}
	}
}
