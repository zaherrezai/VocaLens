namespace VocaLens.Services;

/// <summary>
/// Looks for a newer release shortly after the app opens (at most twice a day) and asks
/// whether to download and install it. The manual check in Settings › Support still works.
/// </summary>
internal static class UpdatePrompt
{
    private const string LastCheckKey = "updates.last-auto-check";
    private static readonly TimeSpan Interval = TimeSpan.FromHours(12);
    private static bool running;

    internal static async Task CheckOnStartAsync()
    {
        if (running || !AppUpdates.Supported) return;
        var last = DateTimeOffset.FromUnixTimeSeconds(Preferences.Default.Get(LastCheckKey, 0L));
        if (DateTimeOffset.UtcNow - last < Interval) return;
        running = true;
        try
        {
            AppUpdate? update;
            try { update = await AppUpdates.CheckAsync(); }
            catch (Exception) { return; } // Offline or GitHub unavailable: stay quiet and try another day
            Preferences.Default.Set(LastCheckKey, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (update == null || Application.Current?.Windows.FirstOrDefault()?.Page is not { } page) return;

            if (!await page.DisplayAlertAsync(UiLanguage.Get("Update available"),
                    $"VocaLens {update.Version} · {update.Size / 1024d / 1024d:0} MB\n\n{UiLanguage.Get("A new version is ready. Download and install it now?")}",
                    UiLanguage.Get("Update"), UiLanguage.Get("Later")))
                return;

            try
            {
                string path = await AppUpdates.DownloadAsync(update, new Progress<double>());
                await AppDiagnostics.RecordAsync(DiagnosticEvent.UpdateDownloadCompleted);
                if (await AppUpdates.OpenInstallAsync(update, path))
                {
                    await AppDiagnostics.RecordAsync(DiagnosticEvent.UpdateInstallOpened);
#if WINDOWS
                    Application.Current?.Quit();
#endif
                }
                else
                    await page.DisplayAlertAsync(UiLanguage.Get("Update available"),
                        UiLanguage.Get("Allow installation, then check for updates again."), "OK");
            }
            catch (Exception)
            {
                await AppDiagnostics.RecordAsync(DiagnosticEvent.UpdateFailed);
                await page.DisplayAlertAsync(UiLanguage.Get("Update available"),
                    UiLanguage.Get("Could not update. Check your connection and try again."), "OK");
            }
        }
        finally { running = false; }
    }
}
