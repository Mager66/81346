using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.View.Resources.ViewModel;
using ELPROCAD.View.Resources.ViewModel.Aspects;

namespace ELPROCAD.CAD.Views.UI.ChangeAttribute.ViewModel
{
	/// <summary>
	/// Holds the editable aspect fields and tracks changes to their designations.
	/// </summary>
	internal class EditAttributeViewModel : DependencyViewModel
	{
		public bool ShowAspect
		{
			get => _showAspect;
			set => SetProperty(ref _showAspect, value);
		}
		private bool _showAspect;

		public IReadOnlyList<AspectFieldViewModel> Fields 
		{
			get => _fields;
			private set
			{
				if(value != _fields)
				{
					_fields = value;
					foreach(var field in _fields)
					{

					}
				}
			}
		}
		private IReadOnlyList<AspectFieldViewModel> _fields;

		/// <summary>
		/// Uses the supplied field view models in their original display order.
		/// </summary>
		public EditAttributeViewModel(IEnumerable<AspectFieldViewModel> fields)
		{
			if (fields == null)
				throw new ArgumentNullException(nameof(fields));

			Fields = Array.AsReadOnly(fields.ToArray());
		}

		/// <summary>
		/// Returns the changed full designations, including fields cleared by the user.
		/// </summary>
		public IReadOnlyDictionary<AspectKind, string> GetChanges()
		{
			return Fields
				.Where(field => field.IsChanged)
				.ToDictionary(field => field.Aspect, field => field.Value);
		}
	}
}
