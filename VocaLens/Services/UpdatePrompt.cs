namespace VocaLens.Services;

/// <summary>Asks the user to install a newer release shortly after the app opens.</summary>
internal interface IUpdatePrompt
{
    /// <summary>
    /// Looks for a newer release (at most every 12 hours) and, when one exists, asks whether to
    /// download and install it. Stays quiet when the device is offline.
    /// </summary>
    Task CheckOnStartAsync();
}

/// <inheritdoc cref="IUpdatePrompt"/>
internal sealed class UpdatePrompt : IUpdatePrompt
{
    private const string LastCheckKey = "updates.last-auto-check";
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(12);

    private readonly IAppUpdates appUpdates;
    private readonly IAppDiagnostics diagnostics;
    private readonly IUserDialogs dialogs;
    private bool isRunning;

    public UpdatePrompt(IAppUpdates appUpdates, IAppDiagnostics diagnostics, IUserDialogs dialogs)
    {
        this.appUpdates = appUpdates;
        this.diagnostics = diagnostics;
        this.dialogs = dialogs;
    }

    /// <inheritdoc/>
    public async Task CheckOnStartAsync()
    {
        if (isRunning || !appUpdates.Supported) return;
        if (!IsCheckDue()) return;

        isRunning = true;
        try
        {
            AppUpdate? update;
            try
            {
                update = await appUpdates.CheckAsync();
            }
            catch (Exception ex)
            {
                // Offline or GitHub not reachable: try again next time.
                System.Diagnostics.Debug.WriteLine(ex);
                return;
            }

            Preferences.Default.Set(LastCheckKey, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (update == null) return;

            string sizeText = $"{update.Size / 1024d / 1024d:0} MB";
            string message = $"VocaLens {update.Version} · {sizeText}\n\n" +
                UiLanguage.Get("A new version is ready. Download and install it now?");
            bool accepted = await dialogs.ConfirmAsync(UiLanguage.Get("Update available"), message,
                UiLanguage.Get("Update"), UiLanguage.Get("Later"));
            if (!accepted) return;

            await DownloadAndInstallAsync(update);
        }
        finally
        {
            isRunning = false;
        }
    }

    /// <summary>True when the last automatic check is more than 12 hours ago.</summary>
    private static bool IsCheckDue()
    {
        long lastSeconds = Preferences.Default.Get(LastCheckKey, 0L);
        DateTimeOffset lastCheck = DateTimeOffset.FromUnixTimeSeconds(lastSeconds);
        return DateTimeOffset.UtcNow - lastCheck >= CheckInterval;
    }

    /// <summary>Downloads the update and opens its installer.</summary>
    private async Task DownloadAndInstallAsync(AppUpdate update)
    {
        try
        {
            string path = await appUpdates.DownloadAsync(update, new Progress<double>());
            await diagnostics.RecordAsync(DiagnosticEvent.UpdateDownloadCompleted);
            if (await appUpdates.OpenInstallAsync(update, path))
            {
                await diagnostics.RecordAsync(DiagnosticEvent.UpdateInstallOpened);
#if WINDOWS
                Application.Current?.Quit();
#endif
            }
            else
            {
                await dialogs.ShowMessageAsync(UiLanguage.Get("Update available"),
                    UiLanguage.Get("Allow installation, then check for updates again."));
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            await diagnostics.RecordAsync(DiagnosticEvent.UpdateFailed);
            await dialogs.ShowMessageAsync(UiLanguage.Get("Update available"),
                UiLanguage.Get("Could not update. Check your connection and try again."));
        }
    }
}
