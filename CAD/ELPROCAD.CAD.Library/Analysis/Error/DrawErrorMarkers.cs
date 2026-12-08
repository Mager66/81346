#if ARX_APP
using AcDb = Autodesk.AutoCAD.DatabaseServices;
using AcEd = Autodesk.AutoCAD.EditorInput; 
using AcGe = Autodesk.AutoCAD.Geometry;
using AcGi = Autodesk.AutoCAD.GraphicsInterface;
#elif BRX_APP || PROGECAD_APP
using AcDb = Teigha.DatabaseServices;
using AcEd = Bricscad.EditorInput;
using AcGe = Teigha.Geometry;
using AcGi = Teigha.GraphicsInterface;
#endif

namespace ELPROCAD.CAD.Library.Analysis.Error
{
	/// <summary>
	/// Displays temporary error markers in the active drawing.
	/// </summary>
	public static class DrawErrorMarkers
	{
		private const double MarkerRadius = 3.0;
		private static readonly List<(AcDb.Circle Circle, string Message)> Markers = new();
		private static AcEd.Editor? _editor;

		public static void Show(AcEd.Editor editor, IEnumerable<(AcGe.Point3d Position, string Message)> errors)
		{
			var manager = AcGi.TransientManager.CurrentTransientManager;
			var viewports = new AcGe.IntegerCollection();

			foreach(var group in errors.GroupBy(error=>error.Position))
			{
				var message = string.Join(Environment.NewLine, group.Select(error => error.Message).Distinct());
				var marker = new AcDb.Circle(group.Key, AcGe.Vector3d.ZAxis, MarkerRadius) { ColorIndex = 1 };

				if (manager.AddTransient(marker, AcGi.TransientDrawingMode.DirectShortTerm, 0, viewports))
					Markers.Add((marker, message));
				else
					marker.Dispose();
			}
			if(Markers.Count > 0)
			{
				_editor = editor;
				_editor.PointMonitor += ShowErrorTooltip;
			}
		}

		
		public static void Clear()
		{
			if (_editor != null)
			{
				_editor.PointMonitor -= ShowErrorTooltip;
				_editor = null;
			}

			if (Markers.Count == 0) 
				return;

			var manager = AcGi.TransientManager.CurrentTransientManager;
			var viewports = new AcGe.IntegerCollection();

			foreach(var (marker, _) in Markers)
			{
				manager.EraseTransient(marker, viewports);
				marker.Dispose();
			}

			Markers.Clear();
		}

		private static void ShowErrorTooltip(object sender, AcEd.PointMonitorEventArgs e)
		{
			if(!e.Context.PointComputed) 
				return;

			var cursor = e.Context.RawPoint;
			var nearestDistanceSquared = MarkerRadius * MarkerRadius;
			string? message = null;

			// The rings lie in the drawing's XY plane.
			foreach(var (circle, markerMessage) in Markers)
			{
				var center = circle.Center;
				var dx=cursor.X - center.X;
				var dy=cursor.Y - center.Y;
				var distanceSquared = dx * dx + dy * dy;

				if(distanceSquared < nearestDistanceSquared)
				{
					nearestDistanceSquared = distanceSquared;
					message = markerMessage;
				}
			}

			if(message != null) 
				e.AppendToolTipText(message);
		}
	}
}
