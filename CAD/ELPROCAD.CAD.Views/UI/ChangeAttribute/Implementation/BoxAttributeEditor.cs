using ELPROCAD.CAD.Views.UI.ChangeAttribute.View;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xaml.Schema;


#if BRX_APP
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
#endif

namespace ELPROCAD.CAD.Views.UI.ChangeAttribute.Implementation
{
	public static class BoxAttributeEditor
	{
		public static bool Edit(AcDb.Database db, AcDb.ObjectId anchorId, ISet<string> visibleTags)
		{
			var fields = ReadFields(db, anchorId);

			var edited = BoxDialog.Edit(
				 location: fields["REF_DES_1"].Value,
				 function: fields["REF_DES_2"].Value,
				 product: fields["REF_DES_3"].Value,
				 window => AcAp.Application.ShowModalWindow(AcAp.Application.MainWindow.Handle, window, true));

			if(!edited.HasValue)
				return false;

			var values = edited.Value;

			using var tr = db.TransactionManager.StartTransaction();

			WriteValue(tr, fields["REF_DES_1"].Id, values.Location, visibleTags);
			WriteValue(tr, fields["REF_DES_2"].Id, values.Function, visibleTags);
			WriteValue(tr, fields["REF_DES_3"].Id, values.Product, visibleTags);

			tr.Commit();
			return true;
		}

		private static Dictionary<string, (AcDb.ObjectId Id, string Value)> ReadFields(AcDb.Database db, AcDb.ObjectId anchorId)
		{
			var requiredTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "REF_DES_1", "REF_DES_2", "REF_DES_3" };

			var fields = new Dictionary<string, (AcDb.ObjectId Id, string Value)>(StringComparer.OrdinalIgnoreCase);

			using var tr = db.TransactionManager.StartOpenCloseTransaction();

			var anchor = (AcDb.BlockReference)tr.GetObject(anchorId, AcDb.OpenMode.ForRead);

			foreach(AcDb.ObjectId attId in anchor.AttributeCollection)
			{
				if (attId.IsErased)
					continue;

				if (tr.GetObject(attId, AcDb.OpenMode.ForRead) is not AcDb.AttributeReference attRef)
					continue;

				if(!requiredTags.Contains(attRef.Tag))
					continue;

				if (fields.ContainsKey(attRef.Tag))
					throw new InvalidOperationException($"The Whitebox anchor has duplicate attribute '{attRef.Tag}'.");

				fields.Add(attRef.Tag, (attId, attRef.TextString));
			}

			foreach(var tag  in requiredTags)
				if(!fields.ContainsKey(tag))
					throw new InvalidOperationException($"The box anchor is missing attribute '{tag}'.");

			return fields;
		}

		private static void WriteValue(AcDb.Transaction tr, AcDb.ObjectId id, string value, ISet<string> visibleTags)
		{
			var attribute = (AcDb.AttributeReference)tr.GetObject(id, AcDb.OpenMode.ForWrite);

			attribute.TextString = value;
			attribute.Invisible =
				!visibleTags.Contains(attribute.Tag) ||
				string.IsNullOrWhiteSpace(value);
		}
	}
}
