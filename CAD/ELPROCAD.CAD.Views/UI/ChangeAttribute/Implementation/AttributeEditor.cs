using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.DataType.Aspects;
using ELPROCAD.CAD.Views.UI.ChangeAttribute.View;
using ELPROCAD.CAD.Views.UI.ChangeAttribute.ViewModel;
using ELPROCAD.View.Resources.ViewModel.Aspects;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Xaml.Schema;


#if BRX_APP
using AcAp = Bricscad.ApplicationServices;
using AcDb = Teigha.DatabaseServices;
#endif

namespace ELPROCAD.CAD.Views.UI.ChangeAttribute.Implementation
{
	public static class AttributeEditor
	{
		public static bool Edit(AcDb.Database db, AcDb.ObjectId anchorId, ISet<string> visibleTags, IObjectExtractor objectExtractor, string separator, AspectDesignations? currentDesignations = null)
		{
			//var fields = ReadFields(db, anchorId);

			// ReadCurrentDesignations uses ReadFields when no current designations were supplied.
			var designations = currentDesignations ?? ReadCurrentDesignations(db, anchorId, objectExtractor, separator, Array.Empty<IReadOnlyList<(string tag, string? Value)>>());

			// Build one editable field for each aspect returned by the extractor.
			var fields = designations.Values.Select(entry =>
				new AspectFieldViewModel(entry.Key, entry.Value, isEnabled: true));

			// Use resolved designations when supplied, otherwise show the block's local attributes.
			var viewModel = new EditAttributeViewModel(fields);

			var dialog = new EditAttributeDialog(viewModel);

			if (AcAp.Application.ShowModalWindow(AcAp.Application.MainWindow.Handle, dialog, true) != true)
			{
				return false;
			}


			//var edited = BoxDialog.Edit(
			//	location: currentDesignations?[AspectKind.Location] ?? fields["REF_DES_1"].Value,
			//	function: currentDesignations?[AspectKind.Function] ?? fields["REF_DES_2"].Value,
			//	product: currentDesignations?[AspectKind.Product] ?? fields["REF_DES_3"].Value,
			//	window => AcAp.Application.ShowModalWindow(
			//		AcAp.Application.MainWindow.Handle, window, true));

			//if (!edited.HasValue)
			//	return false;

			//var values = edited.Value;

			//using var tr = db.TransactionManager.StartTransaction();

			//WriteValue(tr, fields["REF_DES_1"].Id, values.Location, visibleTags);
			//WriteValue(tr, fields["REF_DES_2"].Id, values.Function, visibleTags);
			//WriteValue(tr, fields["REF_DES_3"].Id, values.Product, visibleTags);

			//tr.Commit();
			return true;
		}

		/// <summary>
		/// Reads the current aspect designations using the same extractor as sheet analysis.
		/// </summary>
		/// <summary>
		/// Reads the current designations using the same aspect extractor as sheet analysis.
		/// </summary>
		public static AspectDesignations ReadCurrentDesignations(AcDb.Database database, AcDb.ObjectId blockId,	IObjectExtractor extractor,	string separator, IReadOnlyList<IReadOnlyList<(string Tag, string? Value)>> whiteboxes)
		{
			var attributes = ReadFields(database, blockId)
				.Select(field => (Tag: field.Key, Value: (string?)field.Value.Value))
				.ToArray();

			var extraction = extractor.Extract(attributes, whiteboxes);

			if (!extraction.IsValid)
			{
				throw new InvalidOperationException(string.Join(
					Environment.NewLine,
					extraction.Errors.Select(error => error.Message)));
			}

			// Format all extracted aspects for display, including empty paths.
			var designations = extraction.Aspects.ToDictionary(
				aspect => aspect.Kind,
				aspect => string.Join(separator, aspect.Levels));

			return new AspectDesignations(designations);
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
