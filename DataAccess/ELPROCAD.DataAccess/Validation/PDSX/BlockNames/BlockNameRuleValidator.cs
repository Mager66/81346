using ELPROCAD.DataAccess.Contracts.PDSX.BlockGroups;
using ELPROCAD.DataAccess.Contracts.PDSX.BlockNames;
using FluentValidation;

namespace ELPROCAD.DataAccess.Validation.PDSX.BlockNames
{
	internal sealed class BlockNameRuleValidator : AbstractValidator<IBlockNameRule>
	{
		internal BlockNameRuleValidator()
		{
			RuleFor(x => x.Id).NotEmpty().WithMessage("A rule identifier is required.");

			RuleFor(x => x.Name).Cascade(CascadeMode.Stop)
				.NotEmpty().WithMessage("A rule name is required.")
				.MaximumLength(128).WithMessage("The rule name must not exceed 128 characters.");

			RuleFor(x => x.Pattern).Cascade(CascadeMode.Stop)
				.NotEmpty().WithMessage("A block name pattern is required.")
				.MaximumLength(128).WithMessage("The block name pattern must not exceed 128 characters.")
				.Must(value => !value.Any(char.IsWhiteSpace))
				.WithMessage("The block name pattern must not contain whitespace.");

			RuleFor(x => x.Priority).GreaterThanOrEqualTo(0)
				.WithMessage("The rule priority must not be negative.");

			RuleFor(x => x.AnalysisBehavior)
				.Must(value => value != AnalysisBehavior.Unspecified &&
					Enum.IsDefined(typeof(AnalysisBehavior), value))
				.WithMessage("A supported, explicit analysis behavior is required.");
		}
	}
}
