#if BRX_APP
using ELPROCAD.CAD.Commands.Utils;
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
using AcEd = Bricscad.EditorInput;
using AcGe = Teigha.Geometry;
#endif

namespace ELPROCAD.CAD.Commands.Insertion
{
	internal sealed class BoxInserter
	{
		private const string WhiteboxBlockName = "Whitebox";
		private const string WhiteboxLineType = "DASHDOT";

		internal AcDb.ObjectId? Insert(AcAp.Document doc, AcDb.ObjectId anchorId)
		{
			if(doc == null) 
				throw new ArgumentNullException(nameof(doc));

			var db = doc.Database;

			using var tr = db.TransactionManager.StartTransaction();

			if (tr.GetObject(anchorId, AcDb.OpenMode.ForRead) is not AcDb.BlockReference anchor)
				throw new ArgumentException("The anchor must be a block reference.", nameof(anchorId));

			if (!string.Equals(anchor.Name, WhiteboxBlockName, StringComparison.OrdinalIgnoreCase))
				throw new InvalidOperationException($"Block '{anchor.Name}' is not a Whitebox anchor.");

			var topLeft = anchor.Position;
			var lineTypeId = EnsureLineType(db, tr);

			var ed = doc.Editor;
			var jig = new BoxJig(topLeft, lineTypeId);

			while (true)
			{
				var result = ed.Drag(jig);
				if (result.Status != AcEd.PromptStatus.OK)
					return null;

				if (jig.HasValidCorner)
					break;

				ed.WriteMessage("\nThe corner must be below and to the right of the anchor.");
			}

			var lowerRight = jig.LowerRight;

			var owner = (AcDb.BlockTableRecord)tr.GetObject(anchor.OwnerId, AcDb.OpenMode.ForWrite);

			var boundary = new AcDb.Polyline(4);
			boundary.AddVertexAt(index: 0, pt: new AcGe.Point2d(topLeft.X, topLeft.Y), bulge: 0, startWidth: 0, endWidth: 0);
			boundary.AddVertexAt(index: 1, pt: new AcGe.Point2d(lowerRight.X, topLeft.Y), bulge: 0, startWidth: 0, endWidth: 0);
			boundary.AddVertexAt(index: 2, pt: new AcGe.Point2d(lowerRight.X, lowerRight.Y), bulge: 0, startWidth: 0, endWidth: 0);
			boundary.AddVertexAt(index: 3, pt: new AcGe.Point2d(topLeft.X, lowerRight.Y), bulge: 0, startWidth: 0, endWidth: 0);

			//var blockTable = (AcDb.BlockTable)tr.GetObject(db.BlockTableId, AcDb.OpenMode.ForRead);
			boundary.Elevation = topLeft.Z;
			boundary.Closed = true;
			boundary.LinetypeId = lineTypeId;

			owner.AppendEntity(boundary);
			tr.AddNewlyCreatedDBObject(boundary, true);

			tr.Commit();

			return boundary.ObjectId;
		}

		private static AcDb.ObjectId EnsureLineType(AcDb.Database db, AcDb.Transaction tr)
		{
			var lineTypes = (AcDb.LinetypeTable)tr.GetObject(db.LinetypeTableId, AcDb.OpenMode.ForRead);

			if(!lineTypes.Has(WhiteboxLineType))
			{
				db.LoadLineTypeFile(WhiteboxLineType, "acad.lin");

				lineTypes = (AcDb.LinetypeTable)tr.GetObject(db.LinetypeTableId, AcDb.OpenMode.ForRead);
			}

			if (!lineTypes.Has(WhiteboxLineType))
				throw new InvalidOperationException($"Linetype '{WhiteboxLineType}' could not be loaded.");

			return lineTypes[WhiteboxLineType];
		}
	}
}
