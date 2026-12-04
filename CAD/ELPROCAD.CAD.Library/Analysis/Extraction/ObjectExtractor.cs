using ELPROCAD.APP.Core.Readers.Model;

namespace ELPROCAD.CAD.Library.Analysis.Extraction
{
	/// <summary>
	/// Evaluates the aspect rules of the selected extraction profile.
	/// </summary>
	internal sealed class ObjectExtractor : IObjectExtractor
	{
		private readonly ExtractionProfile _profile;

		internal ObjectExtractor(ExtractionProfile profile) => _profile = profile ?? throw new ArgumentNullException(nameof(profile));

		/// <inheritdoc/>
		public IObjectExtractionResult Extract(
			IReadOnlyList<(string Tag, string? Value)> symbolAttributes,
			IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>> enclosingWhiteboxes)
		{
			if (symbolAttributes == null)
				throw new ArgumentNullException(nameof(symbolAttributes));

			if (enclosingWhiteboxes == null)
				throw new ArgumentNullException(nameof(enclosingWhiteboxes));

			var aspects = new List<IExtractedAspect>();
			var errors = new List<(string AttributeTag, string Message)>();

			foreach (var rule in _profile.AspectRules)
			{
				var kind = ReadAspectKind(rule.Aspect);
				var values = new List<string>();

				foreach (var source in rule.Sources)
				{
					var tag = _profile.AttributeMappings[source.Role];
					var previousValueCount = values.Count;
					var previousErrorCount = errors.Count;

					switch (source.Scope)
					{
						case ExtractionSourceScope.Symbol:
							AppendValue(symbolAttributes, tag, "the symbol", values, errors);
							break;

						case ExtractionSourceScope.EnclosingWhiteboxes:
							for (var i = 0; i < enclosingWhiteboxes.Count; i++)
							{
								AppendValue(
									enclosingWhiteboxes[i],
									tag,
									$"enclosing Whitebox {i + 1}",
									values,
									errors);
							}
							break;

						default:
							throw new InvalidOperationException(
								$"Unsupported extraction source scope '{source.Scope}'.");
					}

					// A required source must contribute at least one value across its scope.
					if (source.Required &&
						values.Count == previousValueCount &&
						errors.Count == previousErrorCount)
					{
						errors.Add((tag,
							$"Aspect '{rule.Aspect}' requires a value for role '{source.Role}' " +
							$"from source '{source.Scope}'."));
					}
				}

				if (values.Count == 0)
					continue;

				switch (rule.Structure)
				{
					case ExtractionStructure.Flat:
						// The separator joins values within a single level.
						aspects.Add(new ExtractedAspect(
							kind,
							AspectStructure.Flat,
							new[] { string.Join(_profile.Separator, values) }));
						break;

					case ExtractionStructure.Hierarchical:
						// Each source value contributes one level in extraction order.
						aspects.Add(new ExtractedAspect(
							kind,
							AspectStructure.Hierarchical,
							values));
						break;

					default:
						throw new InvalidOperationException(
							$"Unsupported extraction structure '{rule.Structure}'.");
				}
			}

			if (errors.Count > 0)
				return new ExtractionResult(Array.Empty<IExtractedAspect>(), errors);

			return new ExtractionResult(aspects, errors);
		}


		private static AspectKind ReadAspectKind(string aspect)
		{
			if (Enum.TryParse<AspectKind>(aspect, ignoreCase: true, out var kind) &&
				string.Equals(Enum.GetName(typeof(AspectKind), kind), aspect, StringComparison.OrdinalIgnoreCase))
			{
				return kind;
			}

			throw new FormatException($"Unknown aspect '{aspect}' in the extraction profile.");
		}

		/// <summary>
		/// Appends a populated attribute value and reports duplicate tags within one block.
		/// </summary>
		private static void AppendValue(
			IReadOnlyList<(string Tag, string? Value)> attributes,
			string tag,
			string sourceDescription,
			List<string> values,
			List<(string AttributeTag, string Message)> errors)
		{
			string? value = null;
			var found = false;

			foreach (var attribute in attributes)
			{
				if (!string.Equals(attribute.Tag, tag, StringComparison.OrdinalIgnoreCase))
					continue;

				if (found)
				{
					errors.Add((tag, $"Attribute '{tag}' occurs more than once in {sourceDescription}."));
					return;
				}

				found = true;
				value = attribute.Value?.Trim();
			}

			if (value != null && value.Length > 0)
				values.Add(value);
		}
	}
}
