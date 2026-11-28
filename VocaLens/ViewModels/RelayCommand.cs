using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Input;
namespace VocaLens.ViewModels
{
    internal class RelayCommand : ICommand
    {
        public readonly Action _execute;
        private readonly Func<Task>? _executeAsync;
        public event EventHandler? CanExecuteChanged;
        public RelayCommand(Func<Task> executeAsync)
        {
            _executeAsync = executeAsync;
        }
        public RelayCommand (Action execute) {
            _execute = execute;
        }
        public bool CanExecute(object? parameter)
        {
            return true;
        }
        public async void Execute(object? parameter)
        {
            if (_executeAsync != null)
            {
                await _executeAsync.Invoke();
            }
            else
            {
                _execute?.Invoke();
            }
        }
    }
}
