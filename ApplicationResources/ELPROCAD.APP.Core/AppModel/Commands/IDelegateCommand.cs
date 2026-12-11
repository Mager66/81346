using System.Windows.Input;

namespace ELPROCAD.APP.Core.AppModel.Commands;

    public interface IDelegateCommand : ICommand
    {
        void OnCanExecuteChanged();
    }
