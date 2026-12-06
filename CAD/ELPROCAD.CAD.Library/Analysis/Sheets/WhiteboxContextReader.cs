using ELPROCAD.CAD.Library.CadEntity;

#if ARX_APP
using AcDb = Autodesk.AutoCAD.DatabaseServices;
using AcGe = Autodesk.AutoCAD.Geometry;
#elif BRX_APP || PROGECAD_APP
using AcDb = Teigha.DatabaseServices;
using AcGe = Teigha.Geometry;
#endif

namespace ELPROCAD.CAD.Library.Analysis.Sheets
{
	internal static class WhiteboxContextReader
	{
		internal static IReadOnlyDictionary<AcDb.ObjectId,
			IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>>> Read(
			AcDb.Transaction transaction,
			IReadOnlyList<CadBlock> anchors,
			IReadOnlyList<CadBlock> symbols,
			IEnumerable<AcDb.ObjectId> polylineIds,
			double tolerance,
			out HashSet<AcDb.ObjectId> boundaryIds)
		{
			var result = new Dictionary<AcDb.ObjectId, IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>>>();

			boundaryIds = new HashSet<AcDb.ObjectId>();

			if(anchors.Count == 0)
				return result;

			var candidates = new List<AcDb.Polyline>();

			foreach(var id in polylineIds)
			{
				if(transaction.GetObject(id, AcDb.OpenMode.ForRead) is AcDb.Polyline boundary && boundary.Closed && boundary.NumberOfVertices >= 3) 
					candidates.Add(boundary);
			}

			var boxes = new List<(AcDb.Polyline Boundary, double area, IReadOnlyList<(string Tag, string? Value)> Attributes)>();

			foreach(var anchor in anchors)
			{
				var matches = candidates.Where(boundary => HasUpperLeftAnchor(boundary, anchor.Position, tolerance)).ToArray();

				// A standalone anchor does not enclose any symbols.
				if(matches.Length  == 0) 
					continue;

				if (matches.Length > 1 || !boundaryIds.Add(matches[0].ObjectId))
					throw new InvalidOperationException($"Whitebox anchor {anchor.ObjectId.Handle} has an ambiguous boundary.");

				var boundary = matches[0];
				
				for(var i = 0; i < boundary.NumberOfVertices; i++)
				{
					if (boundary.GetBulgeAt(i) != 0 || Math.Abs(boundary.GetPoint3dAt(i).Z - anchor.Position.Z) > tolerance)
						throw new InvalidOperationException($"Whitebox boundary {boundary.ObjectId.Handle} must be a horizontal polygon with straight edges.");
				}

				var attributes = anchor.Attributes ?? throw new InvalidOperationException("Whitebox attributes have not been loaded.");

				boxes.Add((
					boundary,
					boundary.Area,
					Array.AsReadOnly(attributes.Select(attribute => (attribute.Tag, (string?)attribute.Value)).ToArray())));
			}

			// A strictly enclosing polygon has a greater area than the polygon inside it.
			var orderedBoxes = boxes.OrderByDescending(box => box.area).ToArray();

			foreach(var symbol in symbols)
			{
				var enclosing = orderedBoxes.Where(box => Contains(box.Boundary, symbol.Position, tolerance)).ToArray();

				for(var i = 1; i < enclosing.Length; i++)
				{
					var outer = enclosing[i - 1].Boundary;
					var inner = enclosing[i].Boundary;
					var intersections = new AcGe.Point3dCollection();

					outer.IntersectWith(inner, AcDb.Intersect.OnBothOperands, intersections, IntPtr.Zero, IntPtr.Zero);

					if (intersections.Count != 0 || !Contains(outer, inner.GetPoint3dAt(0), tolerance))
						throw new InvalidOperationException($"Whiteboxes around block {symbol.ObjectId.Handle} do not form a nested hierarchy.");
				}

				if (enclosing.Length > 0)
					result.Add(symbol.ObjectId, Array.AsReadOnly(enclosing.Select(box => box.Attributes).ToArray()));
			}
			return result;
		}

		private static bool HasUpperLeftAnchor(AcDb.Polyline boundary, AcGe.Point3d anchor, double tolerance)
		{
			var bounds = boundary.GeometricExtents;

			if (Math.Abs(anchor.X - bounds.MinPoint.X) > tolerance ||
				Math.Abs(anchor.Y - bounds.MaxPoint.Y) > tolerance)
				return false;

			for(var i = 0; i < boundary.NumberOfVertices; i++) 
				if(anchor.DistanceTo(boundary.GetPoint3dAt(i)) <= tolerance)
					return true;

			return false;
		}

		private static bool Contains(AcDb.Polyline boundary, AcGe.Point3d point, double tolerance)
		{
			if (Math.Abs(point.Z - boundary.GetPoint3dAt(0).Z) > tolerance ||
				point.DistanceTo(boundary.GetClosestPointTo(point, false)) <= tolerance)
				return false;

			// Count crossings of a horizontal ray. Odd parity means the point is inside.
			var inside = false;
			var previous = boundary.GetPoint3dAt(boundary.NumberOfVertices - 1);

			for(var i = 0; i < boundary.NumberOfVertices;i++)
			{
				var current = boundary.GetPoint3dAt(i);

				if ((previous.Y > point.Y) != (current.Y > point.Y))
				{
					var crossingX = previous.X + (point.Y - previous.Y) *
						(current.X - previous.X) / (current.Y - previous.Y);

					if (point.X < crossingX)
						inside = !inside;
				}

				previous = current;
			}
			return inside;
		}
	}
}
