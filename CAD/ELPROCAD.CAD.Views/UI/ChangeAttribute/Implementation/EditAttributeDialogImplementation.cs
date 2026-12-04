using ELPROCAD.CAD.Views.UI.ChangeAttribute.View;
using System.Windows;

namespace ELPROCAD.CAD.Views.UI.ChangeAttribute.Implementation
{
	internal static class EditAttributeDialogImplementation
	{
		internal static (string location, string function, string product)? Edit(string location, string function, string product, Func<Window, bool?> showModal)
		{
			var dialog = new EditAttributeDialog(location, function, product);

			if (showModal(dialog) != true)
				return null;

			return (dialog.LocationDesignation, dialog.FunctionDesignation, dialog.ProductDesignation);
		}
	}

	public static class BoxDialog
	{
		public static (string Location, string Function, string Product)? Edit(
		string location,
		string function,
		string product,
		Func<Window, bool?> showModal)
		{
			return EditAttributeDialogImplementation.Edit(location, function, product, showModal);
		}
	}
}
