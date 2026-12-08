using ELPROCAD.DataAccess.Contracts.MDBX.Fields;
using ELPROCAD.DataAccess.Contracts.PDSX.Fields;
using FluentValidation;
using System.Globalization;

namespace ELPROCAD.DataAccess.Validation.MDBX.Fields
{
	internal sealed class EngineeringObjectFieldValueValidator : AbstractValidator<IEngineeringObjectFieldValue>
	{
		internal EngineeringObjectFieldValueValidator(IObjectFieldDefinition definition)
		{
			RuleFor(field => field.EngineeringObjectId)
				.NotEmpty()
				.WithMessage("An engineering object identifier is required.");

			RuleFor(field => field.FieldDefinitionId)
				.Cascade(CascadeMode.Stop)
				.NotEmpty()
				.Equal(definition.Id)
				.WithMessage("The supplied definition does not match the field value.");

			RuleFor(field => field.Value)
				.Cascade(CascadeMode.Stop)
				.NotEmpty()
				.WithMessage("A field value is required. Delete the value to clear the field.")
				.Custom((value, context) =>
				{
					switch (definition.DataType)
					{
						case ObjectFieldDataType.Text:
							break;

						case ObjectFieldDataType.Decimal:
							const NumberStyles styles =
								NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

							if (!decimal.TryParse(value, styles, CultureInfo.InvariantCulture, out _))
								context.AddFailure("Enter a decimal value using a decimal point.");

							break;

						default:
							context.AddFailure("The field data type is not supported.");
							break;
					}
				});
		}
	}
}
