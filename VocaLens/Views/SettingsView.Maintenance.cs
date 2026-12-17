using VocaLens.Services;

namespace VocaLens.Views;

/// <summary>Settings page, part 3: updates, diagnostics and feedback.</summary>
public partial class SettingsView
{
    private async void EmailFeedback(object? sender, EventArgs e)
    {
        if (sender is not Button button) return;
        button.IsEnabled = false;
        string title = UiLanguage.Get("Email feedback");
        try
        {
            if (FeedbackEmail.Recipient is not { } recipient)
            {
                await DisplayAlertAsync(title, UiLanguage.Get("The feedback email address is not configured."), "OK");
                return;
            }

            string diagnostics = await AppDiagnostics.PreviewAsync(3);
            string preview = string.IsNullOrEmpty(diagnostics)
                ? UiLanguage.Get("No diagnostic events yet.") : diagnostics;
            if (await DisplayAlertAsync(title, $"{recipient}\n\n{preview}",
                UiLanguage.Get("Open email draft"), UiLanguage.Get("Cancel")))
                await FeedbackEmail.ComposeAsync(recipient, preview);
        }
        catch (Exception)
        {
            await DisplayAlertAsync(title, UiLanguage.Get("Could not open an email draft."), "OK");
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private async void CheckForUpdate(object? sender, EventArgs e)
    {
        CheckUpdates.IsEnabled = false;
        UpdateStatus.IsVisible = true;
        UpdateStatus.Text = "";
        bool checkedRelease = false;
        try
        {
            var update = await AppUpdates.CheckAsync();
            await AppDiagnostics.RecordAsync(DiagnosticEvent.UpdateCheckCompleted);
            checkedRelease = true;
            if (update == null)
            {
                UpdateStatus.Text = UiLanguage.Get("You have the latest version.");
                return;
            }

            if (!await DisplayAlertAsync(UiLanguage.Get("Update available"),
                $"VocaLens {update.Version} · {update.Size / 1024d / 1024d:0} MB",
                UiLanguage.Get("Download"), UiLanguage.Get("Cancel"))) return;

            UpdateStatus.Text = UiLanguage.Get("Downloading update…");
            UpdateProgress.Progress = 0;
            UpdateProgress.IsVisible = true;
            var progress = new Progress<double>(value => UpdateProgress.Progress = value);
            string path = await AppUpdates.DownloadAsync(update, progress);
            await AppDiagnostics.RecordAsync(DiagnosticEvent.UpdateDownloadCompleted);
            bool opened = await AppUpdates.OpenInstallAsync(update, path);
            if (opened)
                await AppDiagnostics.RecordAsync(DiagnosticEvent.UpdateInstallOpened);
            UpdateStatus.Text = !opened ? UiLanguage.Get("Allow installation, then check for updates again.")
                : OperatingSystem.IsAndroid() ? UiLanguage.Get("Confirm the update in Android.")
                : UiLanguage.Get("New version opened.");
#if WINDOWS
            if (opened) Application.Current?.Quit();
#endif
        }
        catch (Exception)
        {
            await AppDiagnostics.RecordAsync(checkedRelease ? DiagnosticEvent.UpdateFailed : DiagnosticEvent.UpdateCheckFailed);
            UpdateStatus.Text = UiLanguage.Get("Could not update. Check your connection and try again.");
        }
        finally
        {
            CheckUpdates.IsEnabled = true;
            UpdateProgress.IsVisible = false;
        }
    }

    private async void ShowDiagnosticLog(object? sender, EventArgs e)
    {
        string title = UiLanguage.Get("Diagnostic log");
        try
        {
            string text = await AppDiagnostics.PreviewAsync();
            if (string.IsNullOrEmpty(text))
            {
                await DisplayAlertAsync(title, UiLanguage.Get("No diagnostic events yet."), UiLanguage.Get("OK"));
                return;
            }
            if (await DisplayAlertAsync(title, text, UiLanguage.Get("Copy log"), UiLanguage.Get("Cancel")))
                await Clipboard.Default.SetTextAsync(text);
        }
        catch (Exception)
        {
            await DisplayAlertAsync(title, UiLanguage.Get("Could not open the diagnostic log."), UiLanguage.Get("OK"));
        }
    }
}
