using VocaLens.ViewModels;

namespace VocaLens.Views;

public partial class SettingsView : ContentPage
{
    internal SettingsView(ScannerViewModel model) // Opens provider preferences
    {
        InitializeComponent();
        PageHeader.Attach(this);
        BindingContext = model;
    }
}
