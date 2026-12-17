using System.ComponentModel;
using System.Text.Json;
using VocaLens.Models;

namespace VocaLens.Services.Ai;

/// <summary>
/// Which online AI provider and model the user chose, and where its API key comes from.
/// </summary>
internal interface IAiProviderSettings : INotifyPropertyChanged
{
    /// <summary>Provider names shown in settings.</summary>
    IReadOnlyList<string> Providers { get; }

    /// <summary>The chosen provider. Unknown names are ignored.</summary>
    string SelectedProvider { get; set; }

    /// <summary>The model name for the chosen provider. An empty value restores the default model.</summary>
    string SelectedModel { get; set; }

    /// <summary>The last JSON answer from the provider, shown in settings for troubleshooting.</summary>
    string LastResponse { get; set; }

    /// <summary>Returns the ready-to-use settings of the chosen provider, or a message that says what is missing.</summary>
    Task<(ProviderSettings? Provider, string Problem)> GetReadyProviderAsync();

    /// <summary>Stores the API key of the chosen provider in secure storage.</summary>
    Task SaveApiKeyAsync(string key);

    /// <summary>Removes the stored API key of the chosen provider.</summary>
    void RemoveApiKey();
}

/// <inheritdoc cref="IAiProviderSettings"/>
internal sealed class AiProviderSettings : IAiProviderSettings
{
    internal const string Gemini = "Google Gemini";
    internal const string OpenAI = "OpenAI";
    internal const string Custom = "Custom";
    private const string ProviderPreference = "ai.provider";

    private readonly IPreferences preferences;
    private readonly ISecureStorage secureStorage;
    private readonly Lazy<AiSettingsFile> localFile = new(ReadLocalFile);
    private string selectedProvider;
    private string lastResponse = string.Empty;

    public AiProviderSettings(IPreferences preferences, ISecureStorage secureStorage)
    {
        this.preferences = preferences;
        this.secureStorage = secureStorage;
        string saved = preferences.Get(ProviderPreference, localFile.Value.Provider);
        selectedProvider = Providers.Contains(saved) ? saved : Gemini;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<string> Providers { get; } = [Gemini, OpenAI, Custom];

    public string SelectedProvider
    {
        get => selectedProvider;
        set
        {
            if (!Providers.Contains(value) || selectedProvider == value) return;
            selectedProvider = value;
            preferences.Set(ProviderPreference, value);
            Changed(nameof(SelectedProvider));
            Changed(nameof(SelectedModel));
        }
    }

    public string SelectedModel
    {
        get => preferences.Get(ModelPreference, DefaultsFor(selectedProvider).Model ?? string.Empty);
        set
        {
            if (string.IsNullOrWhiteSpace(value)) preferences.Remove(ModelPreference);
            else preferences.Set(ModelPreference, value.Trim());
            Changed(nameof(SelectedModel));
        }
    }

    public string LastResponse
    {
        get => lastResponse;
        set
        {
            if (lastResponse == value) return;
            lastResponse = value;
            Changed(nameof(LastResponse));
        }
    }

    /// <inheritdoc/>
    public async Task<(ProviderSettings? Provider, string Problem)> GetReadyProviderAsync()
    {
        var defaults = DefaultsFor(selectedProvider);
        var provider = new ProviderSettings
        {
            BaseUrl = defaults.BaseUrl, ApiKey = defaults.ApiKey, Model = SelectedModel,
            TimeoutSeconds = defaults.TimeoutSeconds, MaxRetries = defaults.MaxRetries
        };
        try
        {
            var saved = await secureStorage.GetAsync(KeyName);
            if (!string.IsNullOrWhiteSpace(saved)) provider.ApiKey = saved;
        }
        catch (Exception ex)
        {
            // Secure storage can be unavailable (for example on an unpackaged desktop build); fall back to the local file.
            System.Diagnostics.Debug.WriteLine(ex);
        }
        if (string.IsNullOrWhiteSpace(provider.ApiKey)) return (null, UiLanguage.Get("No online API key"));
        if (string.IsNullOrWhiteSpace(provider.Model)) return (null, UiLanguage.Get("Online model is not configured"));
        if (selectedProvider == Custom && !Uri.TryCreate(provider.BaseUrl, UriKind.Absolute, out _))
            return (null, UiLanguage.Get("Online model is not configured"));
        return (provider, string.Empty);
    }

    /// <inheritdoc/>
    public Task SaveApiKeyAsync(string key) => secureStorage.SetAsync(KeyName, key.Trim());

    /// <inheritdoc/>
    public void RemoveApiKey() => secureStorage.Remove(KeyName);

    private string ModelPreference => $"ai.model.{selectedProvider}";

    private string KeyName => "provider.key." + selectedProvider;

    private ProviderSettings DefaultsFor(string provider) => provider switch
    {
        Gemini => localFile.Value.Gemini,
        OpenAI => localFile.Value.OpenAI,
        _ => localFile.Value.Custom
    };

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

    /// <summary>Reads gemini.local.json if present, otherwise API keys from environment variables.</summary>
    private static AiSettingsFile ReadLocalFile()
    {
        string[] paths =
        [
            Path.Combine(AppContext.BaseDirectory, "gemini.local.json"),
            Path.Combine(Environment.CurrentDirectory, "gemini.local.json"),
            Path.Combine(FileSystem.AppDataDirectory, "gemini.local.json")
        ];
        foreach (string path in paths.Distinct())
        {
            if (!File.Exists(path)) continue;
            try
            {
                var settings = JsonSerializer.Deserialize<AiSettingsFile>(File.ReadAllText(path), CardResponse.JsonOptions());
                if (settings == null) continue;
                if (!string.IsNullOrWhiteSpace(settings.ApiKey) && string.IsNullOrWhiteSpace(settings.Gemini.ApiKey))
                    settings.Gemini.ApiKey = settings.ApiKey;
                return settings;
            }
            catch (JsonException)
            {
                return new AiSettingsFile();
            }
        }

        var result = new AiSettingsFile();
        result.Gemini.ApiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY")
            ?? Environment.GetEnvironmentVariable("GOOGLE_API_KEY");
        result.OpenAI.ApiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        return result;
    }
}
