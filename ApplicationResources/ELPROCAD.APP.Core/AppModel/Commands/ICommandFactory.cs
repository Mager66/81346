using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ELPROCAD.APP.Core.AppModel.Commands
{
	/// <summary>
	/// Creates commands with callbacks supplied by the caller.
	/// </summary>
	public interface ICommandsFactory
	{
		/// <summary>
		/// Creates a delegate command with an execute callback and an optional condition.
		/// </summary>
		IDelegateCommand CreateDelegateCommand(
			Action<object?> execute,
			Func<object?, bool>? canExecute = null);
	}
}
