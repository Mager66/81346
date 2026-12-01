#if BRX_APP
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
using AcGe = Teigha.Geometry;
#endif

namespace ELPROCAD.CAD.Commands.Insertion
{
	internal sealed class BoxInserter
	{
		private const string WhiteboxBlockName = "Whitebox";
		private const string WhiteboxLineType = "DASHDOT";

		internal AcDb.ObjectId Insert(AcAp.Document doc, AcDb.ObjectId anchorId, AcGe.Point3d lowerRight)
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

			if (lowerRight.X <= topLeft.X || lowerRight.Y >= topLeft.Y)
				throw new ArgumentException("The lower-right point must be below and to the right of the anchor.", nameof(lowerRight));

			var lineTypeId = EnsureLineType(db, tr);

			var blockTable = (AcDb.BlockTable)tr.GetObject(db.BlockTableId, AcDb.OpenMode.ForRead);

			var modelSpace = (AcDb.BlockTableRecord)tr.GetObject(blockTable[AcDb.BlockTableRecord.ModelSpace], AcDb.OpenMode.ForRead);

			var boundary = new AcDb.Polyline(vertices: 4);

			boundary.AddVertexAt(
				index: 0, 
				pt: new AcGe.Point2d(topLeft.X, topLeft.Y),
				bulge: 0,
				startWidth: 0,
				endWidth: 0);

			boundary.AddVertexAt(
				index: 1,
				pt: new AcGe.Point2d(lowerRight.X, topLeft.Y),
				bulge: 0,
				startWidth: 0,
				0);

			boundary.AddVertexAt(
				index: 2,
				new AcGe.Point2d(lowerRight.X, lowerRight.Y),
				bulge: 0,
				startWidth: 0,
				endWidth: 0);

			boundary.AddVertexAt(
				index: 3,
				new AcGe.Point2d(topLeft.X, lowerRight.Y),
				bulge: 0,
				startWidth: 0,
				endWidth: 0);

			boundary.Closed = true;
			boundary.LinetypeId = lineTypeId;

			modelSpace.AppendEntity(boundary);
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
