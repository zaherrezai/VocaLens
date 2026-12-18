using System.Windows.Input;
using VocaLens.Services;
using VocaLens.ViewModels;

namespace VocaLens.ViewModels.Settings;

/// <summary>Support part of the settings page: app updates, the diagnostic log and feedback by email.</summary>
internal sealed class SupportSettingsViewModel : BaseViewModel
{
    private readonly IUserDialogs dialogs;
    private bool isCheckingUpdates, showUpdateProgress, isSendingFeedback;
    private double updateProgress;
    private string updateStatus = "";

    private readonly IAppUpdates appUpdates;
    private readonly IAppDiagnostics diagnostics;
    private readonly IFeedbackEmail feedbackEmail;

    internal SupportSettingsViewModel(IUserDialogs dialogs, IAppUpdates appUpdates, IAppDiagnostics diagnostics,
        IFeedbackEmail feedbackEmail)
    {
        this.dialogs = dialogs;
        this.appUpdates = appUpdates;
        this.diagnostics = diagnostics;
        this.feedbackEmail = feedbackEmail;
        CheckForUpdateCommand = new RelayCommand(CheckForUpdateAsync);
        ShowDiagnosticLogCommand = new RelayCommand(ShowDiagnosticLogAsync);
        EmailFeedbackCommand = new RelayCommand(EmailFeedbackAsync);
    }

    /// <summary>The update button is only shown where the app can update itself.</summary>
    public bool ShowUpdateButton => appUpdates.Supported;

    /// <summary>False while an update check runs.</summary>
    public bool CanCheckUpdates => !isCheckingUpdates;

    /// <summary>Result of the update check, or download state.</summary>
    public string UpdateStatus { get => updateStatus; private set => Set(ref updateStatus, value, nameof(UpdateStatus), nameof(ShowUpdateStatus)); }

    /// <summary>True when there is an update message.</summary>
    public bool ShowUpdateStatus => isCheckingUpdates || UpdateStatus.Length > 0;

    /// <summary>Update download progress from 0 to 1.</summary>
    public double UpdateProgress { get => updateProgress; private set => Set(ref updateProgress, value, nameof(UpdateProgress)); }

    /// <summary>True while the update downloads.</summary>
    public bool ShowUpdateProgress { get => showUpdateProgress; private set => Set(ref showUpdateProgress, value, nameof(ShowUpdateProgress)); }

    /// <summary>False while the feedback email is prepared.</summary>
    public bool CanSendFeedback => !isSendingFeedback;

    /// <summary>Checks GitHub for a newer version and offers to download it.</summary>
    public ICommand CheckForUpdateCommand { get; }

    /// <summary>Shows the diagnostic log and offers to copy it.</summary>
    public ICommand ShowDiagnosticLogCommand { get; }

    /// <summary>Opens an email draft with the last diagnostic events.</summary>
    public ICommand EmailFeedbackCommand { get; }

    private async Task CheckForUpdateAsync()
    {
        if (isCheckingUpdates) return;
        SetChecking(true);
        UpdateStatus = "";
        bool checkedRelease = false;
        try
        {
            var update = await appUpdates.CheckAsync();
            await diagnostics.RecordAsync(DiagnosticEvent.UpdateCheckCompleted);
            checkedRelease = true;
            if (update == null)
            {
                UpdateStatus = UiLanguage.Get("You have the latest version.");
                return;
            }

            if (!await dialogs.ConfirmAsync(UiLanguage.Get("Update available"),
                $"VocaLens {update.Version} · {update.Size / 1024d / 1024d:0} MB",
                UiLanguage.Get("Download"), UiLanguage.Get("Cancel"))) return;

            UpdateStatus = UiLanguage.Get("Downloading update…");
            UpdateProgress = 0;
            ShowUpdateProgress = true;
            var progress = new Progress<double>(value => UpdateProgress = value);
            string path = await appUpdates.DownloadAsync(update, progress);
            await diagnostics.RecordAsync(DiagnosticEvent.UpdateDownloadCompleted);
            bool opened = await appUpdates.OpenInstallAsync(update, path);
            if (opened) await diagnostics.RecordAsync(DiagnosticEvent.UpdateInstallOpened);
            UpdateStatus = !opened ? UiLanguage.Get("Allow installation, then check for updates again.")
                : OperatingSystem.IsAndroid() ? UiLanguage.Get("Confirm the update in Android.")
                : UiLanguage.Get("New version opened.");
#if WINDOWS
            if (opened) Application.Current?.Quit();
#endif
        }
        catch (Exception)
        {
            await diagnostics.RecordAsync(checkedRelease ? DiagnosticEvent.UpdateFailed : DiagnosticEvent.UpdateCheckFailed);
            UpdateStatus = UiLanguage.Get("Could not update. Check your connection and try again.");
        }
        finally
        {
            SetChecking(false);
            ShowUpdateProgress = false;
        }
    }

    private async Task ShowDiagnosticLogAsync()
    {
        string title = UiLanguage.Get("Diagnostic log");
        try
        {
            string text = await diagnostics.PreviewAsync();
            if (string.IsNullOrEmpty(text))
            {
                await dialogs.ShowMessageAsync(title, UiLanguage.Get("No diagnostic events yet."));
                return;
            }
            if (await dialogs.ConfirmAsync(title, text, UiLanguage.Get("Copy log"), UiLanguage.Get("Cancel")))
                await Clipboard.Default.SetTextAsync(text);
        }
        catch (Exception)
        {
            await dialogs.ShowMessageAsync(title, UiLanguage.Get("Could not open the diagnostic log."));
        }
    }

    private async Task EmailFeedbackAsync()
    {
        if (isSendingFeedback) return;
        isSendingFeedback = true;
        OnPropertyChanged(nameof(CanSendFeedback));
        string title = UiLanguage.Get("Email feedback");
        try
        {
            if (feedbackEmail.Recipient is not { } recipient)
            {
                await dialogs.ShowMessageAsync(title, UiLanguage.Get("The feedback email address is not configured."));
                return;
            }
            string lastEvents = await diagnostics.PreviewAsync(3);
            string preview = string.IsNullOrEmpty(lastEvents) ? UiLanguage.Get("No diagnostic events yet.") : lastEvents;
            if (await dialogs.ConfirmAsync(title, $"{recipient}\n\n{preview}", UiLanguage.Get("Open email draft"), UiLanguage.Get("Cancel")))
                await feedbackEmail.ComposeAsync(recipient, preview);
        }
        catch (Exception)
        {
            await dialogs.ShowMessageAsync(title, UiLanguage.Get("Could not open an email draft."));
        }
        finally
        {
            isSendingFeedback = false;
            OnPropertyChanged(nameof(CanSendFeedback));
        }
    }

    private void SetChecking(bool value)
    {
        isCheckingUpdates = value;
        OnPropertyChanged(nameof(CanCheckUpdates));
        OnPropertyChanged(nameof(ShowUpdateStatus));
    }

    private void Set<T>(ref T field, T value, params string[] names)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        foreach (string name in names) OnPropertyChanged(name);
    }
}
