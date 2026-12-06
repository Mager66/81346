using System.IO;

#if BRX_APP
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
using AcGe = Teigha.Geometry;
#endif

namespace ELPROCAD.CAD.Commands.Insertion
{
	internal sealed class WhiteboxBlockInserter
	{
		private readonly string _blockName;

		private readonly string _blockFilePath;

		internal WhiteboxBlockInserter(string blockFilePath, string blockName)
		{
			if (string.IsNullOrWhiteSpace(blockFilePath))
				throw new ArgumentException("A Whitebox block file path is required.", nameof(blockFilePath));

			_blockFilePath = blockFilePath;
			_blockName = blockName;
		}

		internal AcDb.ObjectId Insert(AcAp.Document document, AcGe.Point3d insertionPoint)
		{
			if (document == null)
				throw new ArgumentNullException(nameof(document));

			if (!File.Exists(_blockFilePath))			
				throw new FileNotFoundException("The Whitebox block file could not be found.", _blockFilePath);			

			var db = document.Database;

			using var tr = db.TransactionManager.StartTransaction();

			var blockId = EnsureBlockDefinition(db);

			var blockTable = (AcDb.BlockTable)tr.GetObject(db.BlockTableId, AcDb.OpenMode.ForRead);

			var modelSpace = (AcDb.BlockTableRecord)tr.GetObject(blockTable[AcDb.BlockTableRecord.ModelSpace], AcDb.OpenMode.ForWrite);

			var blockReference = new AcDb.BlockReference(insertionPoint, blockId);

			modelSpace.AppendEntity(blockReference);
			tr.AddNewlyCreatedDBObject(blockReference, true);

			AddAttributes(tr, blockReference, blockId);

			tr.Commit();

			return blockReference.ObjectId;
		}

		private AcDb.ObjectId EnsureBlockDefinition(AcDb.Database targetDb)
		{
			using var tr = targetDb.TransactionManager.StartTransaction();

			var blockTable = (AcDb.BlockTable)tr.GetObject(targetDb.BlockTableId, AcDb.OpenMode.ForRead);

			if(blockTable.Has(_blockName))
			{
				var existingId = blockTable[_blockName];
				tr.Commit();
				return existingId;
			}

			using var sourceDb = new AcDb.Database(buildDefaultDrawing: false, noDocument: true);

			sourceDb.ReadDwgFile(
				fileName: _blockFilePath,
				mode: AcDb.FileOpenMode.OpenForReadAndAllShare,
				allowCPConversion: true,
				password: string.Empty);

			var importedId = targetDb.Insert(_blockName, sourceDb, preserveSourceDatabase: true);

			tr.Commit();

			return importedId;
		}

		private static void AddAttributes(AcDb.Transaction tr, AcDb.BlockReference blockReference, AcDb.ObjectId blkDefinitionId)
		{
			var blockDefinition = (AcDb.BlockTableRecord)tr.GetObject(blkDefinitionId, AcDb.OpenMode.ForRead);

			foreach(AcDb.ObjectId entId in blockDefinition)
			{
				if (tr.GetObject(entId, AcDb.OpenMode.ForRead) is not AcDb.AttributeDefinition attDef)
					continue;

				var attribute = new AcDb.AttributeReference();

				attribute.SetAttributeFromBlock(attDef, blockReference.BlockTransform);

				attribute.TextString = string.Empty;
				attribute.Invisible = true;

				blockReference.AttributeCollection.AppendAttribute(attribute);

				tr.AddNewlyCreatedDBObject(attribute, true);
			}
		}
	}
}
