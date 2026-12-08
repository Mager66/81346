using ELPROCAD.DataAccess.Contracts.PDSX.Fields;
using FluentValidation;

namespace ELPROCAD.DataAccess.Validation.PDSX.Fields
{
	internal sealed class ObjectFieldDefinitionValidator : AbstractValidator<IObjectFieldDefinition>
	{
		internal ObjectFieldDefinitionValidator()
		{
			RuleFor(field => field.ProjectId)
				.NotEmpty()
				.WithMessage("A project identifier is required.");

			RuleFor(field => field.Key)
				.NotEmpty()
				.MaximumLength(64);

			RuleFor(field => field.DisplayName)
				.NotEmpty()
				.MaximumLength(128);

			RuleFor(field => field.DataType)
				.IsInEnum()
				.WithMessage("The field data type is not supported.");

			RuleFor(field => field.Unit)
				.MaximumLength(32);

			RuleFor(field => field.CadAttributeTag)
				.MaximumLength(64)
				.Must(tag => tag == null || !tag.Any(char.IsWhiteSpace))
				.WithMessage("A CAD attribute tag must not contain whitespace.");
		}
	}
}
