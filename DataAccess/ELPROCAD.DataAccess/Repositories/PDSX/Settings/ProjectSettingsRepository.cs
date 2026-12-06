using DevExpress.Xpo;
using ELPROCAD.DataAccess.Contracts.PDSX.Settings;
using ELPROCAD.DataAccess.CRUD;
using ELPROCAD.DataAccess.Models.PDSX.Settings;
using ELPROCAD.DataAccess.Validation;
using ELPROCAD.DataAccess.Validation.PDSX.Settings;
using FluentValidation.Results;

namespace ELPROCAD.DataAccess.Repositories.PDSX.Settings
{
	internal sealed class ProjectSettingsRepository : IProjectSettingsRepository
	{
		private readonly Read _read;
		private readonly Create _create;
		private readonly Update _update;
		private readonly ProjectSettingValidator _validator = new();

		internal ProjectSettingsRepository(Read read, Create create, Update update)
		{
			_read = read ?? throw new ArgumentNullException(nameof(read));
			_create = create ?? throw new ArgumentNullException(nameof(create));
			_update = update ?? throw new ArgumentNullException(nameof(update));
		}

		public IProjectSetting? GetById(Guid projectId, Guid id)
		{
			var setting = _read.GetById<ProjectSetting>(id);

			return setting != null && setting.ProjectId == projectId
				? setting
				: null;
		}

		public IProjectSetting? GetByKey(Guid projectId, string key)
		{
			var settings = GetAll(projectId);

			return settings.FirstOrDefault(x => 
			string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
		}

		public IReadOnlyList<IProjectSetting> GetAll(Guid projectId)
		{
			return _read.GetAll<ProjectSetting>()
				.Where(x => x.ProjectId == projectId)
				.OrderBy(entity => entity.Key, StringComparer.OrdinalIgnoreCase)
				.Cast<IProjectSetting>()
				.ToList()
				.AsReadOnly();
		}

		public (IProjectSetting? Value, ValidationResult Validation) Create(Guid projectId, string key, string value, string description)
		{
			var setting = new ProjectSetting
			{
				Key = key,
				Value = value,
				Description = description,
				ProjectId = projectId
			};

			var result = _create.New(
				setting,
				ent => _validator.Validate(ent),
				CopyNewSetting);

			return (result.Value, result.Validation);
		}

		public (IProjectSetting? Value, ValidationResult Validation) Update(IProjectSetting entity)
		{
			if (entity == null)
				throw new ArgumentNullException(nameof(entity));

			var setting = new ProjectSetting
			{
				Id = entity.Id,
				Key = entity.Key,
				Value = entity.Value,
				Description = entity.Description,
				ProjectId = entity.ProjectId,
				LoadedVersion = entity.LoadedVersion
			};

			var result = _update.Save(
				setting,
				ent => _validator.Validate(ent),
				CopySetting,
				(_, existing) =>
					existing.ProjectId == setting.ProjectId
					? new ValidationResult() : ValidationResults.Failure(
						nameof(entity.ProjectId), "The setting belongs to another project."));

			return (result.Value, result.Validation);
		}

		private static void CopyNewSetting(UnitOfWork uow, ProjectSetting source, ProjectSetting target)
		{
			target.ProjectId = source.ProjectId;
			CopySetting(uow, source, target);
		}

		private static void CopySetting(UnitOfWork uow, ProjectSetting source, ProjectSetting target)
		{
			target.Key = source.Key;
			target.Value = source.Value;
			target.Description = source.Description;
		}
	}
}
