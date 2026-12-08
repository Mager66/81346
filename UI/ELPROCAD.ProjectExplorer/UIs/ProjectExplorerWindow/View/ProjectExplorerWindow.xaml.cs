using ELPROCAD.DataAccess.Repositories.MDBX;
using ELPROCAD.ProjectExplorer.Services;
using ELPROCAD.ProjectExplorer.UIs.ProjectExplorerWindow.ViewModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace ELPROCAD.ProjectExplorer.UIs.ProjectExplorerWindow.View
{
	/// <summary>
	/// Interaction logic for ProjectExplorerWindow.xaml
	/// </summary>
	public partial class ProjectExplorerWindow : Window
	{
		private readonly List<DataGridColumn> _aspectColumns = new();

		public ProjectExplorerWindow()
		{
			InitializeComponent();
		}

		/// <summary>
		/// Forwards tree selection to the view model.
		/// TreeView.SelectedItem cannot be bound directly using TwoWay binding.
		/// </summary>
		private void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
		{
			if (sender is not TreeView tree || tree.DataContext is not ProjectExplorerViewModel viewModel)
				return;

			viewModel.SelectedNode = e.NewValue as ProjectTreeNodeViewModel;
        }

		private void OnProjectDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
		{
			var grid = (DataGrid)sender;

			foreach(var column in _aspectColumns) 
				grid.Columns.Remove(column);

			_aspectColumns.Clear();

			if (e.NewValue is not ProjectExplorerViewModel viewModel)
				return;

			foreach(var aspect in viewModel.ActiveAspects)
			{
				var path = $"AspectValues[{aspect}]";
				var column = new DataGridTextColumn
				{
					Header = aspect,
					Binding = new Binding(path) { FallbackValue = string.Empty },
					SortMemberPath = path
				};

				grid.Columns.Add(column);
				_aspectColumns.Add(column);
			}

			foreach (var (key, header, isDecimal) in viewModel.ObjectFieldColumns)
			{
				var path = $"ObjectFieldValues[{key}]";
				var displayPath = $"{path}.DisplayText";

				var column = new DataGridTextColumn
				{
					Header = header,
					Binding = new Binding(displayPath) { FallbackValue = string.Empty },
					SortMemberPath = isDecimal ? $"{path}.NumericValue" : displayPath
				};

				grid.Columns.Add(column);
				_aspectColumns.Add(column);
			}
		}
    }
}
