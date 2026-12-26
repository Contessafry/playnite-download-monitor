using System;
using System.Windows.Input;

namespace DownloadMonitor.Core
{
    /// <summary>
    /// ICommand that stays executable with zero downloads so Fullscreen themes can
    /// always open the All Downloads panel.
    /// </summary>
    public sealed class RelayCommand : ICommand
    {
        private readonly Action _execute;

        public RelayCommand(Action execute)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        }

        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter)
        {
            return true;
        }

        public void Execute(object? parameter)
        {
            _execute();
        }
    }
}
