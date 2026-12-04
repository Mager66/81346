namespace ELPROCAD.APP.Core.Readers.Model
{
	/// <summary>
	/// Identifies where an attribute role is read and whether it requires a value.
	/// </summary>
	public sealed class ExtractionAttributeSource
	{
		public ExtractionSourceScope Scope { get; }
		public string Role { get; }
		public bool Required { get; }

		internal ExtractionAttributeSource(ExtractionSourceScope scope, string role, bool required)
		{
			Scope = scope;
			Role = role;
			Required = required;
		}
	}
}
