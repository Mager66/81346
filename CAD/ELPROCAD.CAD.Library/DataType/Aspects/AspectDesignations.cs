using ELPROCAD.CAD.Library.Analysis.Extraction;
using System.Collections.ObjectModel;

namespace ELPROCAD.CAD.Library.DataType.Aspects
{
	/// <summary>
	/// Holds the current designation for each supplied aspect.
	/// </summary>
	public sealed class AspectDesignations
	{
		/// <summary>Gets a read-only snapshot of the designations keyed by aspect.</summary>
		public IReadOnlyDictionary<AspectKind, string> Values { get; }

		public AspectDesignations(IReadOnlyDictionary<AspectKind, string> values)
		{
			if (values == null)
				throw new ArgumentNullException(nameof(values));

			Values = new ReadOnlyDictionary<AspectKind, string>(
				values.ToDictionary(entry => entry.Key, entry => entry.Value));
		}

		/// <summary>Gets the designation for an aspect, or an empty string if it was not supplied.</summary>
		public string this[AspectKind kind] =>
			Values.TryGetValue(kind, out var value) ? value : string.Empty;
	}

}
