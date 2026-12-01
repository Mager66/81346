using ELPROCAD.DataAccess.Contracts.PDSX.Settings;
using FluentValidation;

namespace ELPROCAD.DataAccess.Validation.PDSX.Settings
{
	internal sealed class ProjectSettingValidator : AbstractValidator<IProjectSetting>
	{
		internal ProjectSettingValidator()
		{
			RuleFor(setting=>setting.ProjectId)
				.NotEmpty()
				.WithMessage("A project identifier is required.");

			RuleFor(setting => setting.Key)
			.NotEmpty()
			.WithMessage("A setting key is required.");

			RuleFor(setting => setting.Value)
				.NotNull()
				.WithMessage("A setting value is required.");

			RuleFor(setting => setting.Description)
				.NotNull()
				.WithMessage("A setting description is required.");
		}
	}
}
