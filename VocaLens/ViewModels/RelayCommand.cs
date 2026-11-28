using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Input;
namespace VocaLens.ViewModels
{
    internal class RelayCommand : ICommand
    {
        private readonly Action? _execute;
        private readonly Action<object?>? _executeWithParameter;
        private readonly Func<Task>? _executeAsync;
        public event EventHandler? CanExecuteChanged;
        public RelayCommand(Func<Task> executeAsync) // Sets an async action
        {
            _executeAsync = executeAsync;
        }
        public RelayCommand (Action execute) // Sets an action
        {
            _execute = execute;
        }
        public RelayCommand(Action<object?> executeWithParameter) // Sets a parameter action
        {
            _executeWithParameter = executeWithParameter;
        }
        public bool CanExecute(object? parameter) // Allows command execution
        {
            return true;
        }
        public async void Execute(object? parameter) // Runs the command
        {
            if (_executeAsync != null)
            {
                await _executeAsync.Invoke();
            }
            else
            {
                if (_executeWithParameter != null)
                {
                    _executeWithParameter.Invoke(parameter);
                }
                else
                {
                    _execute?.Invoke();
                }
            }
        }
    }
}
