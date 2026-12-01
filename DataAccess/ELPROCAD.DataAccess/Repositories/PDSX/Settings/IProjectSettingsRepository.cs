using ELPROCAD.DataAccess.Contracts.PDSX.Settings;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.PDSX.Settings
{
	public interface IProjectSettingsRepository
	{
		/// <summary>
		/// Finds a setting by its identifier within the project.
		/// </summary>
		IProjectSetting? GetById(Guid projectId, Guid id);


		/// <summary>
		/// Finds a setting by its key within the project.
		/// </summary>
		IProjectSetting? GetByKey(Guid projectId, string key);

		/// <summary>
		/// Returns the project's settings ordered by key.
		/// </summary>
		IReadOnlyList<IProjectSetting> GetAll(Guid projectId);


		/// <summary>
		/// Validates and creates a project setting.
		/// The key must be unique within the project.
		/// </summary>
		(IProjectSetting? Value, ValidationResult Validation) Create(Guid projectId, string key, string value, string description);

		/// <summary>
		/// Validates and updates a project setting using its loaded version.
		/// </summary>
		(IProjectSetting? Value, ValidationResult Validation) Update(IProjectSetting entity);
	}
}
