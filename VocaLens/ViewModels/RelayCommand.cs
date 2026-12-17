using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Input;
namespace VocaLens.ViewModels
{
    /// <summary>An ICommand that runs a method; used for XAML command bindings.</summary>
    internal class RelayCommand : ICommand
    {
        private readonly Action? _execute;
        private readonly Action<object?>? _executeWithParameter;
        private readonly Func<Task>? _executeAsync;
        public event EventHandler? CanExecuteChanged;
        /// <summary>Sets an async action.</summary>
        public RelayCommand(Func<Task> executeAsync)
        {
            _executeAsync = executeAsync;
        }
        /// <summary>Sets an action.</summary>
        public RelayCommand (Action execute)
        {
            _execute = execute;
        }
        /// <summary>Sets a parameter action.</summary>
        public RelayCommand(Action<object?> executeWithParameter)
        {
            _executeWithParameter = executeWithParameter;
        }
        /// <summary>Allows command execution.</summary>
        public bool CanExecute(object? parameter)
        {
            return true;
        }
        /// <summary>Runs the command.</summary>
        public async void Execute(object? parameter)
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
