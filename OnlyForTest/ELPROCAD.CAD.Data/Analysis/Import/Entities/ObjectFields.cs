using ELPROCAD.DataAccess.Contracts.PDSX.Fields;
using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.DataAccess.Repositories.PDSX;
using System.Globalization;

namespace ELPROCAD.CAD.Data.Analysis.Import
{
	/// <summary>
	/// Imports field values from main CAD symbols using the project mappings in PDSX.
	/// Saves each engineering object's field changes together in MDBX.
	/// </summary>
	public sealed partial class ObjectFields
	{
		private readonly IPdsxRepository _pdsx;
		private readonly IMdbxRepository _mdbx;

		internal ObjectFields(IPdsxRepository pdsx, IMdbxRepository mdbx)
		{
			_pdsx = pdsx?? throw new ArgumentNullException(nameof(pdsx));
			_mdbx = mdbx?? throw new ArgumentNullException(nameof(mdbx));
		}

		/// Imports configured CAD fields from the main symbols on the analyzed sheet.
		/// </summary>
		internal void ImportObjectFields(ImportContext context)
		{
			var definitions = _pdsx.ObjectFieldDefinition.GetAll(context.ProjectId)
				.Where(definition => !string.IsNullOrWhiteSpace(definition.CadAttributeTag))
				.ToArray();

			if (definitions.Length == 0)
				return;

			var groups = context.Items
				.Where(item =>
					!item.IsMember &&
					!item.IsReferenceContact &&
					!context.FailedBlocks.Contains(item.Block.ObjectId) &&
					context.ResolvedObjects.ContainsKey(item.Block.ObjectId))
				.GroupBy(item => context.ResolvedObjects[item.Block.ObjectId]);

			foreach (var group in groups)
			{
				try
				{
					var values = ReadObjectFieldValues(group, definitions);
					if (values.Count == 0)
						continue;

					var validation = _mdbx.EngineeringObjectFieldValue.ApplyChanges(
						context.ProjectId, group.Key, values);

					if (!validation.IsValid)
					{
						throw new InvalidOperationException(string.Join(
							Environment.NewLine,
							validation.Errors.Select(error => error.ErrorMessage)));
					}
				}
				catch (Exception exception) when (
					exception is ArgumentException || exception is InvalidOperationException)
				{
					foreach (var item in group)
						context.Fail(item.Block.ObjectId, exception.Message);
				}
			}
		}

		/// <summary>
		/// Collects and validates the field values before writing any of them.
		/// A null value means that an existing value should be cleared.
		/// </summary>
		private static IReadOnlyCollection<(IObjectFieldDefinition Definition, string? Value)>
			ReadObjectFieldValues(IEnumerable<ImportBlock> mainSymbols,	IReadOnlyList<IObjectFieldDefinition> definitions)
		{
			var values = new Dictionary<Guid, (IObjectFieldDefinition Definition, string? Value)>();

			foreach (var item in mainSymbols)
			{
				var attributes = item.Block.Attributes
					?? throw new InvalidOperationException("Block attributes have not been loaded.");

				var byTag = attributes.ToLookup(
					attribute => attribute.Tag, StringComparer.OrdinalIgnoreCase);

				foreach (var definition in definitions)
				{
					var tag = definition.CadAttributeTag!;
					var matches = byTag[tag].ToArray();

					if (matches.Length == 0)
						continue;

					if (matches.Length > 1)
					{
						throw new InvalidOperationException(
							$"Attribute '{tag}' occurs more than once on block {item.Block.ObjectId.Handle}.");
					}

					var value = ReadObjectFieldValue(definition, matches[0].Value);

					if (values.TryGetValue(definition.Id, out var previous) &&
						!string.Equals(previous.Value, value, StringComparison.Ordinal))
					{
						throw new InvalidOperationException(
							$"Main symbols request different values for field '{definition.Key}'.");
					}

					values[definition.Id] = (definition, value);
				}
			}

			return values.Values;
		}

		/// <summary>
		/// Preserves text values and converts decimal values to invariant culture for storage.
		/// </summary>
		/// <returns>Null when the CAD attribute is empty or contains only whitespace.</returns>
		/// <exception cref="InvalidOperationException">
		/// The value is not a valid decimal or the field data type is unsupported.
		/// </exception>
		private static string? ReadObjectFieldValue(IObjectFieldDefinition definition, string rawValue)
		{
			if (string.IsNullOrWhiteSpace(rawValue))
				return null;

			switch (definition.DataType)
			{
				case ObjectFieldDataType.Text:
					return rawValue;

				case ObjectFieldDataType.Decimal:
					const NumberStyles styles =
						NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

					// Accept a decimal comma or point in CAD. Store the number invariantly.
					var text = rawValue.Trim().Replace(',', '.');

					if (!decimal.TryParse(text, styles, CultureInfo.InvariantCulture, out var number))
					{
						throw new InvalidOperationException(
							$"Attribute '{definition.CadAttributeTag}' requires a decimal value.");
					}

					return number.ToString("0.############################", CultureInfo.InvariantCulture);

				default:
					throw new InvalidOperationException(
						$"Field '{definition.Key}' has an unsupported data type.");
			}
		}
		
	}
}
