using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Library.AppModel.Observable;

namespace ELPROCAD.View.Resources.ViewModel.Aspects
{
	public class AspectFieldViewModel : ObservableObject
	{
		public string Value
		{
			get => _value;
			set
			{
				var newValue = value ?? string.Empty;
				if (string.Equals(_value, newValue, StringComparison.OrdinalIgnoreCase))
					return;

				_value = newValue;
				OnPropertyChanged(nameof(Value));
				OnPropertyChanged(nameof(IsChanged));
			}
		}
		private string _value;

		public bool IsEnabled
		{
			get => _isEnabled;
			set => SetProperty(ref _isEnabled, value);
		}
		private bool _isEnabled = false;

		/// <summary>
		/// Gets or sets the validation error displayed next to this field.
		/// </summary>
		public string? ErrorMessage
		{
			get => _errorMessage;
			set
			{
				if (_errorMessage == value)
					return;

				_errorMessage = value;
				OnPropertyChanged(nameof(ErrorMessage));
			}
		}
		private string? _errorMessage;

		public bool IsChanged => !string.Equals(Value, OriginalValue, StringComparison.Ordinal);

		public AspectKind Aspect { get; }
		public string OriginalValue { get; }	

		public AspectFieldViewModel(AspectKind aspect, string value, bool isEnabled = false)
		{
			Aspect = aspect;
			OriginalValue = value ?? string.Empty;
			_value = OriginalValue;
			_isEnabled = isEnabled;
		}		
	}
}
