using ELPROCAD.CAD.Views.UI.ChangeAttribute.ViewModel;
using System.Windows;
using System.Windows.Controls;

namespace ELPROCAD.CAD.Views.UI.ChangeAttribute.View
{
	/// <summary>
	/// Interaction logic for EditAttributeDialog.xaml
	/// </summary>
	internal partial class EditAttributeDialog : Window, IDisposable
	{
		internal EditAttributeDialog(EditAttributeViewModel vm)
		{
			InitializeComponent();

			DataContext = vm;

			ContentRendered += FocusInitialField;
		}

		/// <summary>
		/// Focus the first visible, editable field that already has a value.
		/// </summary>
		private void FocusInitialField(object? sender, EventArgs e)
		{
			ContentRendered -= FocusInitialField;

			if (DataContext is not EditAttributeViewModel viewModel)
				return;

			// Find the first populated field that can receive focus.
			foreach(var field in viewModel.Fields)
			{
				if (!field.IsEnabled || string.IsNullOrEmpty(field.Value))
					continue;

				if (AspectFields.ItemContainerGenerator.ContainerFromItem(field) is not ContentPresenter presenter)
					continue;

				if(presenter.ContentTemplate?.FindName("AspectRule", presenter) is not TextBox textBox)
					continue;

				if(!textBox.IsVisible || !textBox.IsEnabled || textBox.IsReadOnly || textBox.Focus())
					continue;

				// Place the caret after the text without selecting it.
				textBox.Select(textBox.Text.Length, 0);
				return;
			}				
		}

		private void Accept_Click(object sender, RoutedEventArgs e) => DialogResult = true;

		public void Dispose()
		{
			throw new NotImplementedException();
		}
	}
}
