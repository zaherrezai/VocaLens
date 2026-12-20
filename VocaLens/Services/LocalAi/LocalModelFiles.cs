namespace VocaLens.Services.LocalAi;

/// <summary>Downloads, finds and deletes the model files of the local AI on this device.</summary>
internal interface ILocalModelFiles
{
    /// <summary>The full path of the model file on this device (it may not exist yet).</summary>
    string PathOf(LocalModelInfo model);

    /// <summary>True when the model file is downloaded completely.</summary>
    bool IsInstalled(LocalModelInfo model);

    /// <summary>
    /// Downloads the model file. A stopped download continues where it stopped.
    /// </summary>
    /// <param name="model">The model to download.</param>
    /// <param name="progress">Receives the progress from 0 to 1. Can be null.</param>
    /// <param name="token">Stops the download.</param>
    Task DownloadAsync(LocalModelInfo model, IProgress<double>? progress, CancellationToken token);

    /// <summary>Deletes the model file and any half-downloaded file.</summary>
    void Delete(LocalModelInfo model);
}

/// <summary>Keeps the model files in the app data folder, in the sub folder "models".</summary>
internal sealed class LocalModelFiles : ILocalModelFiles
{
    private const int BufferSize = 1024 * 1024;
    private static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly string folder;

    /// <summary>Creates the file store.</summary>
    /// <param name="appDataFolder">The app data folder, for example FileSystem.AppDataDirectory.</param>
    public LocalModelFiles(string appDataFolder)
    {
        folder = Path.Combine(appDataFolder, "models");
    }

    /// <inheritdoc/>
    public string PathOf(LocalModelInfo model) => Path.Combine(folder, model.FileName);

    /// <inheritdoc/>
    public bool IsInstalled(LocalModelInfo model)
    {
        var file = new FileInfo(PathOf(model));
        return file.Exists && file.Length == model.SizeBytes;
    }

    /// <inheritdoc/>
    public async Task DownloadAsync(LocalModelInfo model, IProgress<double>? progress, CancellationToken token)
    {
        if (IsInstalled(model)) return;
        Directory.CreateDirectory(folder);
        string finalPath = PathOf(model);
        string partPath = finalPath + ".part";

        long alreadyDownloaded = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
        if (alreadyDownloaded > model.SizeBytes)
        {
            File.Delete(partPath);
            alreadyDownloaded = 0;
        }

        if (alreadyDownloaded < model.SizeBytes)
            await DownloadRestAsync(model, partPath, alreadyDownloaded, progress, token);

        if (new FileInfo(partPath).Length != model.SizeBytes)
            throw new IOException("The model download is incomplete. Try again to continue it.");
        File.Move(partPath, finalPath, true);
        ExcludeFromBackup(finalPath);
        progress?.Report(1);
    }

    /// <summary>Downloads the part of the file that is still missing and adds it to the .part file.</summary>
    private static async Task DownloadRestAsync(LocalModelInfo model, string partPath, long start,
        IProgress<double>? progress, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, model.DownloadUrl);
        if (start > 0) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(start, null);
        using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();

        // When the server ignores the range and sends the whole file, start the file again.
        bool continues = start > 0 && response.StatusCode == System.Net.HttpStatusCode.PartialContent;
        long written = continues ? start : 0;
        using var input = await response.Content.ReadAsStreamAsync(token);
        using var output = new FileStream(partPath, continues ? FileMode.Append : FileMode.Create, FileAccess.Write,
            FileShare.None, BufferSize, true);

        var buffer = new byte[BufferSize];
        int lastPercent = -1;
        while (true)
        {
            int read = await input.ReadAsync(buffer, token);
            if (read == 0) break;
            await output.WriteAsync(buffer.AsMemory(0, read), token);
            written += read;
            int percent = (int)(written * 100 / model.SizeBytes);
            if (percent != lastPercent)
            {
                lastPercent = percent;
                progress?.Report((double)written / model.SizeBytes);
            }
        }
    }

    /// <inheritdoc/>
    public void Delete(LocalModelInfo model)
    {
        string path = PathOf(model);
        if (File.Exists(path)) File.Delete(path);
        if (File.Exists(path + ".part")) File.Delete(path + ".part");
    }

    /// <summary>On iPhone: keeps the large model file out of the iCloud backup. It can be downloaded again.</summary>
    private static void ExcludeFromBackup(string path)
    {
#if IOS
        using var url = Foundation.NSUrl.FromFilename(path);
        url.SetResource(Foundation.NSUrl.IsExcludedFromBackupKey, Foundation.NSNumber.FromBoolean(true));
#endif
    }
}
