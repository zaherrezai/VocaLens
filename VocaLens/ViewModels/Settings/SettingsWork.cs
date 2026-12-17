using VocaLens.ViewModels;

namespace VocaLens.ViewModels.Settings;

/// <summary>
/// Shared "something is running" flags of the settings page. While a download or an offline model
/// task runs, the language pickers and the other download buttons are locked.
/// </summary>
internal sealed class SettingsWork : BaseViewModel
{
    private bool isDownloading;
    private bool isOfflineBusy;

    /// <summary>True while a dictionary or OCR package is downloaded or removed.</summary>
    internal bool IsDownloading
    {
        get => isDownloading;
        set
        {
            if (isDownloading == value) return;
            isDownloading = value;
            Changed();
        }
    }

    /// <summary>True while an offline translation model task runs.</summary>
    internal bool IsOfflineBusy
    {
        get => isOfflineBusy;
        set
        {
            if (isOfflineBusy == value) return;
            isOfflineBusy = value;
            Changed();
        }
    }

    /// <summary>True when any task runs.</summary>
    public bool IsBusy => IsDownloading || IsOfflineBusy;

    /// <summary>True when no task runs.</summary>
    public bool IsIdle => !IsBusy;

    private void Changed()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsIdle));
    }
}
