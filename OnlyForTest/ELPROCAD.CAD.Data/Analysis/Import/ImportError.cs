namespace ELPROCAD.CAD.Data.Analysis.Import
{
	/// <summary>
	/// Describes an import error and its position in the drawing.
	/// </summary>
	public sealed class ImportError
	{
		public string Message { get; }
		public string DrawingName { get; }
		public string DrawingPath { get; }
		public long? Handle { get; }
		public string? Layer { get; }

		/// <summary>Gets the position in drawing world coordinates, when available.</summary>
		public (double X, double Y, double Z)? Position { get; }

		internal ImportError(string message, string drawingName, string drawingPath, long? handle, string? layer, (double X, double Y, double Z)? position)
		{
			Message = message;
			DrawingName = drawingName;
			DrawingPath = drawingPath;
			Handle = handle;
			Layer = layer;
			Position = position;
		}
	}
}
