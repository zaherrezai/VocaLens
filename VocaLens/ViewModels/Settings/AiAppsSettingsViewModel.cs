using System.Text;
using System.Windows.Input;
using VocaLens.Services;
using VocaLens.Services.AiApps;

namespace VocaLens.ViewModels.Settings;

/// <summary>
/// "AI apps on this computer" part of the settings page (Windows only): connects Claude Desktop,
/// ChatGPT / Codex and Gemini CLI to the local VocaLens card tools, or removes the connection.
/// </summary>
internal sealed class AiAppsSettingsViewModel : BaseViewModel
{
    private readonly IAiAppConnector connector;
    private readonly IUserDialogs dialogs;
    private string status = "";
    private bool isBusy;

    internal AiAppsSettingsViewModel(IAiAppConnector connector, IUserDialogs dialogs)
    {
        this.connector = connector;
        this.dialogs = dialogs;
        ConnectCommand = new RelayCommand(ConnectAsync);
        DisconnectCommand = new RelayCommand(DisconnectAsync);
        RefreshStatus();
    }

    /// <summary>The section is only shown where the card tools are installed (Windows).</summary>
    public bool IsVisible => connector.IsSupported;

    /// <summary>Section title.</summary>
    public string Heading => UiLanguage.Get("AI apps on this computer");

    /// <summary>Short explanation under the title.</summary>
    public string Description => UiLanguage.Get("Let Claude Desktop, ChatGPT or Gemini CLI read and edit your cards. The card files stay on this computer. When you ask an AI app about your cards, the cards it reads are sent to that app's service, like the rest of the chat.");

    /// <summary>Text of the connect button.</summary>
    public string ConnectText => UiLanguage.Get("Connect AI apps");

    /// <summary>Text of the disconnect button.</summary>
    public string DisconnectText => UiLanguage.Get("Disconnect AI apps");

    /// <summary>One line per AI app found, with its state, plus hints after a change.</summary>
    public string Status { get => status; private set { status = value; OnPropertyChanged(nameof(Status)); } }

    /// <summary>False while a change is written.</summary>
    public bool IsIdle => !isBusy;

    /// <summary>Registers the card tools in every AI app found.</summary>
    public ICommand ConnectCommand { get; }

    /// <summary>Removes the card tools from every AI app found.</summary>
    public ICommand DisconnectCommand { get; }

    /// <summary>Updates the texts after the app language changed.</summary>
    internal void Localize()
    {
        RefreshStatus();
        OnAllPropertiesChanged();
    }

    private async Task ConnectAsync()
    {
        await RunAsync(() => connector.ConnectAll(), true);
    }

    private async Task DisconnectAsync()
    {
        await RunAsync(() => connector.DisconnectAll(), false);
    }

    private async Task RunAsync(Func<IReadOnlyList<AiAppResult>> change, bool connecting)
    {
        if (isBusy || !IsVisible)
        {
            return;
        }
        SetBusy(true);
        try
        {
            IReadOnlyList<AiAppResult> results = await Task.Run(change);
            if (results.Count == 0)
            {
                Status = UiLanguage.Get("No supported AI app was found. Install Claude Desktop, ChatGPT or Gemini CLI first.");
                return;
            }

            var text = new StringBuilder();
            foreach (AiAppResult result in results.Where(entry => !entry.Success))
            {
                text.AppendLine($"{result.AppName}: {UiLanguage.Get("Could not change the settings")} ({result.Error})");
            }
            text.Append(StatusLines());
            if (connecting)
            {
                text.AppendLine();
                text.Append(UiLanguage.Get("Restart the AI app to use your cards. To create or change cards, close VocaLens first."));
            }
            Status = text.ToString().Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await dialogs.ShowMessageAsync(Heading, ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void RefreshStatus()
    {
        if (!IsVisible)
        {
            return;
        }
        string lines = StatusLines();
        Status = lines.Length > 0
            ? lines
            : UiLanguage.Get("No supported AI app was found. Install Claude Desktop, ChatGPT or Gemini CLI first.");
    }

    private string StatusLines()
    {
        var text = new StringBuilder();
        foreach ((string appName, bool isConnected) in connector.FindApps())
        {
            text.AppendLine($"{appName}: {UiLanguage.Get(isConnected ? "Connected" : "Not connected")}");
        }
        return text.ToString().Trim();
    }

    private void SetBusy(bool value)
    {
        isBusy = value;
        OnPropertyChanged(nameof(IsIdle));
    }
}
