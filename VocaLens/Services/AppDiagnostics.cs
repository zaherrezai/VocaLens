namespace VocaLens.Services;

/// <summary>Events that can be written to the local diagnostics log.</summary>
internal enum DiagnosticEvent
{
    AppStarted,
    ImageRecognitionCompleted,
    ImageRecognitionFailed,
    OcrDownloadFailed,
    OfflineModelDownloadTimedOut,
    CardCompletionFailed,
    UpdateCheckCompleted,
    UpdateCheckFailed,
    UpdateDownloadCompleted,
    UpdateInstallOpened,
    UpdateFailed
}

/// <summary>A small local log of app events.</summary>
internal interface IAppDiagnostics
{
    /// <summary>Adds one event to the local diagnostics log.</summary>
    Task RecordAsync(DiagnosticEvent entry);

    /// <summary>Returns the last log entries as text for the feedback message.</summary>
    Task<string> PreviewAsync(int count = AppDiagnostics.MaxEntries);
}

/// <summary>A small local log of app events that the user can send with feedback. No personal text is stored.</summary>
internal sealed class AppDiagnostics : IAppDiagnostics
{
    internal const int MaxEntries = 100;
    private readonly SemaphoreSlim gate = new(1, 1);
    private static string LogPath => Path.Combine(FileSystem.AppDataDirectory, "diagnostics.log");

    /// <inheritdoc/>
    public async Task RecordAsync(DiagnosticEvent entry)
    {
        await gate.WaitAsync();
        try
        {
            string path = LogPath;
            string[] previous = File.Exists(path) ? await File.ReadAllLinesAsync(path) : [];
            var lines = previous.TakeLast(MaxEntries - 1)
                .Append($"{DateTimeOffset.UtcNow:O} {entry}");
            await File.WriteAllLinesAsync(path + ".tmp", lines);
            File.Move(path + ".tmp", path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A diagnostic write must never interrupt the operation being observed.
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<string> PreviewAsync(int count = MaxEntries)
    {
        await gate.WaitAsync();
        try
        {
            string path = LogPath;
            if (!File.Exists(path)) return "";
            string[] lines = await File.ReadAllLinesAsync(path);
            return string.Join(Environment.NewLine, lines.TakeLast(count));
        }
        finally
        {
            gate.Release();
        }
    }
}
