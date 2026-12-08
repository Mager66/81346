namespace ELPROCAD.ProjectExplorer.UIs.ProjectExplorerWindow.ViewModel
{
	internal sealed class ProjectExplorerFieldValue
	{
		public string DisplayText { get; }
		public decimal? NumericValue { get; }

		internal ProjectExplorerFieldValue(string displayText, decimal? numericValue = null)
		{
			DisplayText = displayText;
			NumericValue = numericValue;
		}
	}
}
