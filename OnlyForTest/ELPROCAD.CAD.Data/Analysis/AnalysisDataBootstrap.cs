using ELPROCAD.APP.Core.AppModel.Names;
using ELPROCAD.APP.Core.Readers;
using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Data.Analysis.Import;
using ELPROCAD.DataAccess;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.DataAccess.Repositories.PDSX;
using Microsoft.Extensions.DependencyInjection;

namespace ELPROCAD.CAD.Data.Analysis
{
	public static class AnalysisDataBootstrap
	{
		public static IServiceCollection AddAnalysisDataAccess(this IServiceCollection services, string projectDirectory)
		{
			if (services == null)
				throw new ArgumentNullException(nameof(services));

			if (string.IsNullOrWhiteSpace(projectDirectory))
				throw new ArgumentException(
					"A project directory is required.",
					nameof(projectDirectory));

			var directory = Path.GetFullPath(projectDirectory);

			services.AddSingleton<ExtractionProfile>(provider =>
			{
				var pdsx = provider.GetRequiredService<IPdsxRepository>();
				var project = pdsx.Project.GetAll().Single();

				var prjStandard = pdsx.ProjectSettings.GetByKey(project.Id, KnownProjectSettingsKey.ProjectStandard)?.Value;

				if (prjStandard == null || string.IsNullOrWhiteSpace(prjStandard))
					throw new InvalidOperationException("The project has no ProjectStandard setting.");

				var reader = provider.GetRequiredService<IExtractionProfileReader>();
				var json = File.ReadAllText(Path.Combine(directory, "Extraction.json"));

				return reader.ReadProfile(json, prjStandard);
			});			

			ELPROCAD.DataAccess.DependencyInjection.AddElprocadDataAccess(services);

			services.AddSingleton<IPdsxRepository>(provider =>
			{
				var initializer = provider.GetRequiredService<IDataAccessInitializer>();

				var repository = initializer.InitializePdsx(Path.Combine(directory, "ELPROCAD.pdsx")); // ToDo: Change to project name

				// Create the project once for this analysis proof of concept
				if (repository.Project.GetAll().Count == 0)
				{
					var result = repository.Project.Create(
						"TEST-81346",
						directory,
						"CAD location analysis test");

					if (!result.Validation.IsValid)
					{
						throw new InvalidOperationException(
							string.Join(
								Environment.NewLine,
								result.Validation.Errors.Select(
									error => error.ErrorMessage)));
					}
				}
				return repository;
			});

			services.AddSingleton<IMdbxRepository>(provider =>
			{
				var initializer = provider.GetRequiredService<IDataAccessInitializer>();

				return initializer.InitializeMdbx(Path.Combine(directory, "ELPROCAD.mdbx"));
			});

			services.AddScoped<AnalysisBlockImporter>();
			services.AddScoped<LocationTreeReader>();
			services.AddScoped<CadSymbolLinkReconciler>(provider =>
			new CadSymbolLinkReconciler(provider.GetRequiredService<IMdbxRepository>()));

			return services;
		}

	}
}
