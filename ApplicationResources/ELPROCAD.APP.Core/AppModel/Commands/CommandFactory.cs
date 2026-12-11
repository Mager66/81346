namespace ELPROCAD.APP.Core.AppModel.Commands
{
	/// <summary>
	/// Creates commands with callbacks supplied by the caller.
	/// </summary>
	public sealed class CommandsFactory : ICommandsFactory
	{
		/// <inheritdoc />
		public IDelegateCommand CreateDelegateCommand(
			Action<object?> execute,
			Func<object?, bool>? canExecute = null)
		{
			return new DelegateCommand(execute, canExecute);
		}
	}
}
