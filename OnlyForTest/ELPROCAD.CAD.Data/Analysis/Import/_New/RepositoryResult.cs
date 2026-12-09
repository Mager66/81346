using FluentValidation.Results;
using System.Text.Json;

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	/// <summary>
	/// Validates repository results and reads required JSON properties.
	/// </summary>
	internal static class RepositoryResult
	{
		/// <summary>
		/// Reads a required property from a JSON object and verifies its value kind.
		/// </summary>
		/// <exception cref="JsonException">
		/// The parent is not an object, the property is missing, or its value kind differs from the expected kind.
		/// </exception>
		internal static JsonElement Require(JsonElement parent, string propertyName, JsonValueKind expectedKind)
		{
			if (parent.ValueKind != JsonValueKind.Object ||
				!parent.TryGetProperty(propertyName, out var value) ||
				value.ValueKind != expectedKind)
			{
				throw new JsonException(
					$"Fältet '{propertyName}' måste finnas och ha typen {expectedKind}.");
			}

			return value;
		}

		/// <summary>
		/// Returns the value from a successful repository operation.
		/// </summary>
		/// <exception cref="InvalidOperationException">
		/// The operation failed validation or completed without returning a value.
		/// </exception>
		internal static T Require<T>((T? Value, ValidationResult Validation) result) where T : class
		{
			if (!result.Validation.IsValid)
			{
				throw new InvalidOperationException(
					string.Join(
						Environment.NewLine,
						result.Validation.Errors
							.Select(error => error.ErrorMessage)
							.Distinct()));
			}

			return result.Value
				?? throw new InvalidOperationException(
					"The operation succeeded without returning a value.");
		}
	}
}
