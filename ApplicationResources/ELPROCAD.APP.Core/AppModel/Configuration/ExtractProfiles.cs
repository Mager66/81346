using ELPROCAD.APP.Core.Readers;
using ELPROCAD.APP.Core.Readers.Model;
using System.Collections.ObjectModel;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ELPROCAD.APP.Core.AppModel.Configuration
{
	/// <summary>
	/// Reads a JSON configuration and selects the profile for a drawing standard.
	/// </summary>
	internal sealed class ExtractProfiles : IExtractionProfileReader
	{
		/// <summary>
		/// Validates the profile selected for the drawing standard and returns it
		/// as a typed extraction profile.
		/// </summary>
		/// <param name="json">The JSON array of extraction profiles.</param>
		/// <param name="drawStandard">The drawing standard to look up.</param>
		public ExtractionProfile ReadProfile(string json, string drawStandard)
		{
			var profile = ReadProfileElement(json, drawStandard);

			var fields = new List<string>
			{
				"schemaVersion",
				"drawStandard",
				"profileId",
				"separator",
				"attributeMappings",
				"aspectRules",
				"whiteboxAnchorBlockName"
			};

			if (profile.Element("presentation") != null)
				fields.Add("presentation");

			var settings = ReadObject(profile, fields.ToArray());
			var version = settings["schemaVersion"];

			if ((string?)version.Attribute("type") != "number" || version.Value != "1")
				throw new FormatException("Only extraction schema version 1 is supported.");

			var separator = ReadString(settings["separator"]);

			if (separator.Length != 1 || char.IsWhiteSpace(separator[0]) || char.IsControl(separator[0]))
				throw new FormatException("A single visible separator character is required.");

			var attributeMappings = ReadAttributeMappings(settings["attributeMappings"]);
			var aspectRules = ReadAspectRules(settings["aspectRules"], attributeMappings);

			var whiteboxAnchorBlockName = ReadString(settings["whiteboxAnchorBlockName"]).Trim();

			if (whiteboxAnchorBlockName.Length == 0)
				throw new FormatException("'whiteboxAnchorBlockName' must contain a block name.");

			return new ExtractionProfile(
				ReadString(settings["drawStandard"]),
				ReadString(settings["profileId"]),
				separator,
				attributeMappings,				
				ReadPresentationAttributes(profile),
				aspectRules,
				whiteboxAnchorBlockName);
		}

		/// <summary>
		/// Reads the JSON configuration and returns the single profile that matches
		/// the specified drawing standard. The match is case-insensitive.
		/// </summary>
		/// <param name="json">The JSON array of extraction profiles.</param>
		/// <param name="drawStandard">The drawing standard to look up.</param>
		private XElement ReadProfileElement(string json, string drawStandard)
		{
			if (json == null)
				throw new ArgumentNullException(nameof(json));

			if (drawStandard == null)
				throw new ArgumentNullException(nameof(drawStandard));

			if (json.Length > 65536)
				throw new FormatException("The extraction profile exceeds the supported size.");

			RequireSingleRoot(json);

			XElement root;

			try
			{
				// The framework JSON reader avoids introducing a CAD or third-party JSON dependency.
				using (var reader = JsonReaderWriterFactory.CreateJsonReader(
					Encoding.UTF8.GetBytes(json), XmlDictionaryReaderQuotas.Max))
					root = XElement.Load(reader);
			}
			catch (Exception ex) when (ex is XmlException || ex is InvalidOperationException)
			{
				throw new FormatException("The extraction profile is not valid JSON.", ex);
			}

			var matches = root.Elements()
				.Where(element => string.Equals(
					(string?)element.Element("drawStandard"),
					drawStandard,
					StringComparison.OrdinalIgnoreCase))
				.ToArray();

			if (matches.Length == 0)
				throw new FormatException($"No extraction profile exists for drawing standard '{drawStandard}'.");

			if (matches.Length > 1)
				throw new FormatException($"Multiple extraction profiles exist for drawing standard '{drawStandard}'.");

			return matches[0];
		}

		/// <summary>
		/// Maps each configured role to its CAD attribute tag.
		/// Role names are matched case-insensitively and must be unique.
		/// </summary>
		/// <param name="mappings">The JSON array of role and tag mappings.</param>
		private static IReadOnlyDictionary<string, string> ReadAttributeMappings(XElement mappings)
		{
			if ((string?)mappings.Attribute("type") != "array")
				throw new FormatException("'attributeMappings' must be an array.");

			var tagsByRole = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

			foreach (var item in mappings.Elements())
			{
				var mapping = ReadObject(item, "role", "tag");
				var role = ReadString(mapping["role"]).Trim();
				var tag = ReadString(mapping["tag"]);

				if (role.Length == 0)
					throw new FormatException("An attribute mapping requires a role.");

				if (!ValidTag(tag))
					throw new FormatException($"Invalid attribute tag for role '{role}'.");

				if (tagsByRole.ContainsKey(role))
					throw new FormatException($"Duplicate attribute role '{role}'.");

				tagsByRole.Add(role, tag);
			}
			return new ReadOnlyDictionary<string, string>(tagsByRole);
		}

		/// <summary>
		/// Returns the CAD attribute tags in the display order defined by the profile.
		/// </summary>
		/// <param name="profile">The selected extraction profile.</param>
		/// <returns>
		/// An ordered, read-only list of attribute tags, or an empty list if no
		/// presentation is configured.
		/// </returns>
		private static IReadOnlyList<string> ReadPresentationAttributes(XElement profile)
		{
			var presentation = profile.Element("presentation");

			if (presentation == null)
				return Array.Empty<string>();

			var attributes = ReadObject(presentation, "attributes")["attributes"];

			if ((string?)attributes.Attribute("type") != "array")
				throw new FormatException("'presentation.attributes' must be an array.");

			return Array.AsReadOnly(attributes.Elements().Select(ReadString).ToArray());
		}

		/// <summary>
		/// Reads one rule per aspect and preserves the order of its sources.
		/// </summary>
		private static IReadOnlyList<ExtractionAspectRule> ReadAspectRules(XElement element, IReadOnlyDictionary<string, string> attributeMappings)
		{
			if ((string?)element.Attribute("type") != "array")
				throw new FormatException("'aspectRules' must be an array.");

			var rules = new List<ExtractionAspectRule>();
			var aspects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			foreach(var item in element.Elements())
			{
				var rule = ReadObject(item, "aspect", "structure", "sources");
				var aspect = ReadString(rule["aspect"]).Trim();

				if (aspect.Length == 0)
					throw new FormatException("An aspect rule requires an aspect name.");

				if (!aspects.Add(aspect))
					throw new FormatException($"Duplicate rule for aspect '{aspect}'.");

				var structureName = ReadString(rule["structure"]);
				var structure = structureName switch
				{
					"Flat" => ExtractionStructure.Flat,
					"Hierarchical" => ExtractionStructure.Hierarchical,
					_ => throw new FormatException($"Unknown structure '{structureName}' for aspect '{aspect}'.")
				};

				var sources = ReadAspectSources(rule["sources"], aspect, attributeMappings);
				rules.Add(new ExtractionAspectRule(aspect, structure, sources));
			}
			return rules.AsReadOnly();
		}

		/// <summary>
		/// Reads sources in configuration order and verifies that each role is mapped.
		/// </summary>
		private static IReadOnlyList<ExtractionAttributeSource> ReadAspectSources(XElement element, string aspect, IReadOnlyDictionary<string, string> attributeMappings)
		{
			if ((string?)element.Attribute("type") != "array" || !element.HasElements)
				throw new FormatException($"Aspect '{aspect}' requires a non-empty 'sources' array.");

			var sources = new List<ExtractionAttributeSource>();

			foreach (var item in element.Elements())
			{
				var source = ReadObject(item, "scope", "role", "required");
				var scopeName = ReadString(source["scope"]);
				var scope = scopeName switch
				{
					"Symbol" => ExtractionSourceScope.Symbol,
					"EnclosingWhiteboxes" => ExtractionSourceScope.EnclosingWhiteboxes,
					_ => throw new FormatException($"Unknown source scope '{scopeName}' for aspect '{aspect}'.")
				};

				var role = ReadString(source["role"]).Trim();

				if (!attributeMappings.ContainsKey(role))
					throw new FormatException($"Aspect '{aspect}' refers to unmapped attribute role '{role}'.");

				var required = source["required"];

				if ((string?)required.Attribute("type") != "boolean" ||	!bool.TryParse(required.Value, out var isRequired))
				{
					throw new FormatException($"'required' must be a boolean for role '{role}' in aspect '{aspect}'.");
				}

				sources.Add(new ExtractionAttributeSource(scope, role, isRequired));
			}
			return sources.AsReadOnly();
		}

		/// <summary>
		/// Reads a JSON object and indexes its properties by name using a case-sensitive comparison.
		/// </summary>
		/// <param name="element">The element produced by the JSON reader.</param>
		/// <param name="names">The exact set of required property names.</param>
		/// <exception cref="FormatException">
		/// The element is not a JSON object, contains unexpected metadata,
		/// or has unknown, duplicate, or missing properties.
		/// </exception>
		private static Dictionary<string, XElement> ReadObject(XElement element, params string[] names)
		{
			if ((string?)element.Attribute("type") != "object" || element.Attributes().Any(x => x.Name != "type"))
				throw new FormatException("A configuration object is required without JSON type metadata.");

			var result = new Dictionary<string, XElement>(StringComparer.Ordinal);

			foreach (var child in element.Elements())
			{
				var name = child.Name.LocalName;
				if (!names.Contains(name) || result.ContainsKey(name))
					throw new FormatException($"Unknown or duplicate configuration setting '{name}'.");

				result.Add(name, child);
			}
			if (names.Any(name => !result.ContainsKey(name)))
				throw new FormatException("The extraction profile is missing required settings.");

			return result;
		}

		/// <summary>
		/// Returns the text of an element that represents a JSON string.
		/// </summary>
		/// <param name="element">The element produced by the JSON reader.</param>
		/// <exception cref="FormatException">
		/// The element is not marked as a string or contains child elements.
		/// </exception>
		private static string ReadString(XElement element)
		{
			if ((string?)element.Attribute("type") != "string" || element.HasElements)
				throw new FormatException($"Configuration setting '{element.Name.LocalName}' must be a string.");
			return element.Value;
		}

		/// <summary>
		/// Checks that the attribute tag has a value and contains no whitespace.
		/// </summary>
		private static bool ValidTag(string value) =>
			!string.IsNullOrWhiteSpace(value) && !value.Any(char.IsWhiteSpace);

		/// <summary>
		/// Requires a root array and rejects content after it.
		/// </summary>
		private void RequireSingleRoot(string json)
		{
			var text = json.Trim();

			if (text.Length == 0 || text[0] != '[')
				throw new FormatException("A JSON profile object is required.");

			var depth = 0;
			var quoted = false;
			var escaped = false;

			for (var i = 0; i < text.Length; i++)
			{
				var c = text[i];
				if (quoted)
				{
					if (escaped) escaped = false;
					else if (c == '\\') escaped = true;
					else if (c == '"') quoted = false;
					continue;
				}
				if (c == '"') quoted = true;
				else if (c == '[' || c == '{')
					depth++;
				else if ((c == ']' || c == '}') && --depth == 0)
				{
					if (i != text.Length - 1)
						throw new FormatException("Unexpected content after the extraction profile.");
					return;
				}
			}

			throw new FormatException("The extraction profile is incomplete.");
		}
	}
}
