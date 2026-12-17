using System.ComponentModel;
using VocaLens.Services;
using VocaLens.Services.Ai;

namespace VocaLens.ViewModels;

/// <summary>
/// The online-AI part of the settings page: provider, model, API key and the last AI answer.
/// Language, theme and download settings are still handled directly by the page.
/// </summary>
internal sealed class SettingsViewModel : BaseViewModel
{
    private readonly IAiProviderSettings aiSettings;
    private readonly IAppStatus status;

    public SettingsViewModel(IAiProviderSettings aiSettings, IAppStatus status)
    {
        this.aiSettings = aiSettings;
        this.status = status;
        aiSettings.PropertyChanged += Forward;
        status.PropertyChanged += Forward;
    }

    public IReadOnlyList<string> Providers => aiSettings.Providers;

    /// <summary>The chosen provider. Cannot change while a card request is running.</summary>
    public string SelectedProvider
    {
        get => aiSettings.SelectedProvider;
        set
        {
            if (IsBusy || value == aiSettings.SelectedProvider) return;
            aiSettings.SelectedProvider = value;
            status.Message = $"{value} selected.";
        }
    }

    /// <summary>The model name of the chosen provider. Cannot change while a card request is running.</summary>
    public string SelectedModel
    {
        get => aiSettings.SelectedModel;
        set
        {
            if (!IsBusy) aiSettings.SelectedModel = value;
        }
    }

    /// <summary>The last JSON answer from the AI provider.</summary>
    public string LastAiResponse => aiSettings.LastResponse;

    public bool IsBusy => status.IsBusy;
    /// <summary>True when no card request is running; the provider and model fields bind to this.</summary>
    public bool IsIdle => !status.IsBusy;

    /// <summary>Stores the API key for the chosen provider. Returns false when secure storage is unavailable.</summary>
    internal async Task<bool> SaveApiKeyAsync(string key)
    {
        try
        {
            await aiSettings.SaveApiKeyAsync(key);
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return false;
        }
    }

    /// <summary>Removes the stored API key. Returns false when secure storage is unavailable.</summary>
    internal bool RemoveApiKey()
    {
        try
        {
            aiSettings.RemoveApiKey();
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return false;
        }
    }

    private void Forward(object? sender, PropertyChangedEventArgs change)
    {
        switch (change.PropertyName)
        {
            case nameof(IAiProviderSettings.SelectedProvider):
                OnPropertyChanged(nameof(SelectedProvider));
                break;
            case nameof(IAiProviderSettings.SelectedModel):
                OnPropertyChanged(nameof(SelectedModel));
                break;
            case nameof(IAiProviderSettings.LastResponse):
                OnPropertyChanged(nameof(LastAiResponse));
                break;
            case nameof(IAppStatus.IsBusy):
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(IsIdle));
                break;
        }
    }
}
