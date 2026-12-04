using System.Windows;

namespace ELPROCAD.CAD.Views.UI.ChangeAttribute.View
{
	/// <summary>
	/// Interaction logic for EditAttributeDialog.xaml
	/// </summary>
	internal partial class EditAttributeDialog : Window, IDisposable
	{
		internal string LocationDesignation => LocationInput.Text.Trim();
		internal string FunctionDesignation => FunctionInput.Text.Trim();
		internal string ProductDesignation => ProductInput.Text.Trim();

		internal EditAttributeDialog(string location, string function, string product)
		{
			InitializeComponent();

			LocationInput.Text = location;
			FunctionInput.Text = function;
			ProductInput.Text = product;
		}

		private void Accept_Click(object sender, RoutedEventArgs e) => DialogResult = true;

		public void Dispose()
		{
			throw new NotImplementedException();
		}
	}
}
