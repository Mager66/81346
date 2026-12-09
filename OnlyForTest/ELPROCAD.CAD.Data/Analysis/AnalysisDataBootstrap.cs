using DevExpress.Xpo;
using ELPROCAD.APP.Core.AppModel.Names;
using ELPROCAD.APP.Core.Readers;
using ELPROCAD.APP.Core.Readers.Model;
using ELPROCAD.CAD.Data.Analysis.Import;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.DataAccess;
using ELPROCAD.DataAccess.Contracts.PDSX.Fields;
using ELPROCAD.DataAccess.Contracts.PDSX.Settings;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.DataAccess.Repositories.PDSX;
using Microsoft.Extensions.DependencyInjection;

namespace ELPROCAD.CAD.Data.Analysis
{
	public static class AnalysisDataBootstrap
	{
		public static IServiceCollection AddAnalysisDataAccess(this IServiceCollection services, string pdsxPath)
		{
			if (services == null)
				throw new ArgumentNullException(nameof(services));

			var directory = Path.GetDirectoryName(pdsxPath);

			if (string.IsNullOrWhiteSpace(directory))
				throw new ArgumentException(
					"A project directory is required.",
					nameof(directory));			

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

				var repository = initializer.InitializePdsx(pdsxPath); // ToDo: Change to project name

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

					// TODO: Delete all hard coded project data in here for real app
					var project = repository.Project.GetAll().Single();
					var key = KnownProjectSettingsKey.ProjectStandard;

					if (repository.ProjectSettings.GetByKey(project.Id, key) == null)
					{
						var settingResult = repository.ProjectSettings.Create(
							project.Id,
							key,
							"IEC81346",
							"Drawing standard for the IEC 81346 test project.");

						if (!settingResult.Validation.IsValid)
						{
							throw new InvalidOperationException(string.Join(
								Environment.NewLine,
								settingResult.Validation.Errors.Select(error => error.ErrorMessage)));
						}
					}
				}

				var projectId = repository.Project.GetAll().Single().Id;
				var aspectsKey = KnownProjectSettingsKey.ActiveAspects;

				// TODO: Here is where I create fake aspects for the project
				if(repository.ProjectSettings.GetByKey(projectId, aspectsKey) == null)
				{
					var result = repository.ProjectSettings.Create(
						projectId,
						aspectsKey,
						"Location,Function,Product",
						"Aspects displayed in ProjectExplorer");

					if(!result.Validation.IsValid && repository.ProjectSettings.GetByKey(projectId, aspectsKey) == null)
						throw new InvalidOperationException(string.Join(
							Environment.NewLine,
							result.Validation.Errors.Select(error => error.ErrorMessage)));
				}

				// TODO Here is the fake field associations made for tests
				EnsureField("Description", "Beskrivning", ObjectFieldDataType.Text, "TX_1");
				EnsureField("MotorPower", "Motoreffekt", ObjectFieldDataType.Decimal, "TX_2");
				
				void EnsureField(string key, string displayName, ObjectFieldDataType dataType, string tag)
				{
					var fields = repository.ObjectFieldDefinition;
					if (fields.GetByKey(projectId, key) != null)
						return;

					var result = fields.Create(projectId, key, displayName, dataType, tag);

					if(!result.Validation.IsValid)
						throw new InvalidOperationException(string.Join(
							Environment.NewLine,
							result.Validation.Errors.Select(error => error.ErrorMessage)));
				}

				return repository;
			});

			services.AddSingleton<IMdbxRepository>(provider =>
			{
				var initializer = provider.GetRequiredService<IDataAccessInitializer>();
				var mdbxPath = Path.ChangeExtension(pdsxPath, ".mdbx");
				return initializer.InitializeMdbx(mdbxPath);
			});

			services.AddScoped<AnalysisBlockImporter>();
			services.AddScoped<LocationTreeReader>();
			services.AddScoped<CadSymbolLinkReconciler>(provider =>
			new CadSymbolLinkReconciler(provider.GetRequiredService<IMdbxRepository>()));
			services.AddObjectExtraction();

			return services;
		}

	}
}
