using System;

namespace ELPROCAD.APP.Core.AppModel.Commands
{
	/// <summary>
	/// Implements a command using callbacks for execution and availability.
	/// </summary>
	public class DelegateCommand : IDelegateCommand
    {
		private readonly Action<object?> executionAction;
		private readonly Func<object?, bool>? canExecutePredicate;

		/// <summary>
		/// Creates a command with an execute callback and an optional condition.
		/// </summary>
		public DelegateCommand(Action<object?> execute,	Func<object?, bool>? canExecute = null)
		{
			executionAction = execute ?? throw new ArgumentNullException(nameof(execute));
			canExecutePredicate = canExecute;
		}

		/// <summary>
		/// Notifies consumers that the command's availability may have changed.
		/// </summary>
		public event EventHandler? CanExecuteChanged;

		public void OnCanExecuteChanged()
		{
			CanExecuteChanged?.Invoke(this, EventArgs.Empty);
		}

		public bool CanExecute(object? parameter)
		{
			return canExecutePredicate?.Invoke(parameter) ?? true;
		}

		public void Execute(object? parameter)
		{
			if (!CanExecute(parameter))
			{
				throw new InvalidOperationException(
					"The command is not valid for execution. Check CanExecute before calling Execute.");
			}

			executionAction(parameter);
		}
	}
}
