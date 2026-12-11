using ELPROCAD.APP.Core.AppModel.Commands;
using ELPROCAD.CAD.Library.Analysis.Extraction;
using ELPROCAD.CAD.Views.Delegates;
using ELPROCAD.CAD.Views.UI.ChangeAttribute.Implementation;
using ELPROCAD.View.Resources.ViewModel;
using ELPROCAD.View.Resources.ViewModel.Aspects;
using System.Windows.Input;

namespace ELPROCAD.CAD.Views.UI.ChangeAttribute.ViewModel
{
	/// <summary>
	/// Holds the editable aspect fields and tracks changes to their designations.
	/// </summary>
	internal class EditAttributeViewModel : DependencyViewModel
	{
		private readonly ValidateAttributeChanges _validateChanges;
		private readonly ApplyAspectChanges _saveChanges;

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

		public ICommand OnOkCmd { get; }

		/// <summary>
		/// Uses the supplied field view models in their original display order.
		/// </summary>
		public EditAttributeViewModel(IEnumerable<AspectFieldViewModel> fields, ICommandsFactory commandsFactory, ValidateAttributeChanges validateChanges, ApplyAspectChanges saveChanges)
		{
			if (fields == null) throw new ArgumentNullException(nameof(fields));
			if (commandsFactory == null) throw new ArgumentNullException(nameof(commandsFactory));

			Fields = Array.AsReadOnly(fields.ToArray());

			_validateChanges = validateChanges ?? throw new ArgumentNullException(nameof(validateChanges));
			_saveChanges = saveChanges ?? throw new ArgumentNullException(nameof(saveChanges));

			OnOkCmd = commandsFactory.CreateDelegateCommand(_ => PerformOkCmd());
			_saveChanges = saveChanges;
		}

		public event EventHandler? CloseRequested;


		private void PerformOkCmd()
		{
			var changes = AttributeEditor.GetFieldChanges(Fields);
			System.Diagnostics.Debugger.Break();
			if (changes.Count == 0)
			{
				CloseRequested?.Invoke(this, EventArgs.Empty);
				return;
			}

			// Validate the full set of changes before writing anything.
			var errors = _validateChanges(changes);

			foreach(var field in Fields)
			{
				field.ErrorMessage = errors.TryGetValue(field.Aspect, out var message)
					? message
					: null;
			}

			// Keep the dialog open so the user can correct the marked fields.
			if (errors.Count > 0)
				return;

			// Close the dialog only after the save succeeds.
			if(_saveChanges(changes))
				CloseRequested.Invoke(this, EventArgs.Empty);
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
