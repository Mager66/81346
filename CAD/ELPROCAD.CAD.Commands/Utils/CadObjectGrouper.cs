#if BRX_APP
using AcDb = Teigha.DatabaseServices;
#endif

namespace ELPROCAD.CAD.Commands.Utils
{
	internal static class CadObjectGrouper
	{
		internal static string Group(AcDb.Database db, AcDb.ObjectId anchorId, AcDb.ObjectId boundaryId)
		{
			if(db == null) 
				throw new ArgumentNullException(nameof(db));

			using var tr = db.TransactionManager.StartTransaction();

			var groups = (AcDb.DBDictionary)tr.GetObject(db.GroupDictionaryId, AcDb.OpenMode.ForWrite);

			var groupName = $"ELPROCAD_WHITEBOX_{Guid.NewGuid():N}";

			var group = new AcDb.Group(groupName, selectable: true);

			groups.SetAt(groupName, group);
			tr.AddNewlyCreatedDBObject(group, true);

			group.Append(new AcDb.ObjectIdCollection(new[]
			{
				anchorId, 
				boundaryId
			}));

			tr.Commit();

			return groupName;
		}
	}
}
