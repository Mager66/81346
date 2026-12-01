using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using FluentValidation;

namespace ELPROCAD.DataAccess.Validation.PDSX.BlockGroups
{
	internal sealed class BlockGroupValidator : AbstractValidator<IBlockGroup>
	{
		internal BlockGroupValidator()
		{
			RuleFor(x => x.Id).NotEmpty().WithMessage("A group identifier is required.");

			RuleFor(x => x.EpcGroupId)
				.Must(id => !id.HasValue || id.Value != Guid.Empty)
				.WithMessage("The ELPROCAD source group identifier must be null or a non-empty GUID.");

			RuleFor(x => x.Code).Cascade(CascadeMode.Stop)
				.NotEmpty().WithMessage("A group code is required.")
				.MaximumLength(32).WithMessage("The group code must not exceed 32 characters.");

			RuleFor(x => x.Name).Cascade(CascadeMode.Stop)
				.NotEmpty().WithMessage("A group name is required.")
				.MaximumLength(128).WithMessage("The group name must not exceed 128 characters.");

			RuleFor(x => x.Description).Cascade(CascadeMode.Stop)
				.NotNull().WithMessage("The description must not be null.")
				.MaximumLength(1024).WithMessage("The description must not exceed 1024 characters.");

			RuleFor(x => x.AnalysisBehavior)
				.Must(value => Enum.IsDefined(typeof(AnalysisBehavior), value))
				.WithMessage("The analysis behavior is not supported.");
		}
	}
}
