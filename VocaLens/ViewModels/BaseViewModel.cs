using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;

namespace VocaLens.ViewModels
{
    /// <summary>Base class for view models: raises PropertyChanged so bindings update.</summary>
    public abstract class BaseViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        /// <summary>Tells bindings that a property changed.</summary>
        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(propertyName)
            );
        }

        /// <summary>Tells bindings that every property may have changed, for example after the app language changed.</summary>
        protected void OnAllPropertiesChanged() => OnPropertyChanged(string.Empty);
    }
}
