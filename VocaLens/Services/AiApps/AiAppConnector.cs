namespace VocaLens.Services.AiApps;

/// <inheritdoc cref="IAiAppConnector"/>
internal sealed class AiAppConnector : IAiAppConnector
{
    private const string ServerFileName = "VocaLens.Mcp.exe";

    /// <summary>The card tools shipped inside the app folder (publish\mcp\VocaLens.Mcp.exe).</summary>
    private static string BundledServer => Path.Combine(AppContext.BaseDirectory, "mcp", ServerFileName);

    /// <summary>
    /// Where the card tools are copied to: "&lt;app data&gt;\mcp\". This path stays the same after app updates,
    /// and the server finds the library one folder up.
    /// </summary>
    private static string InstalledServer => Path.Combine(FileSystem.AppDataDirectory, "mcp", ServerFileName);

    /// <inheritdoc/>
    public bool IsSupported => DeviceInfo.Platform == DevicePlatform.WinUI && File.Exists(BundledServer);

    /// <inheritdoc/>
    public IReadOnlyList<(string AppName, bool IsConnected)> FindApps()
    {
        var result = new List<(string AppName, bool IsConnected)>();
        if (!IsSupported)
        {
            return result;
        }
        foreach (AiAppConfig app in AiAppFinder.ForCurrentUser().FindApps())
        {
            bool connected;
            try
            {
                connected = app.IsConnected();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            {
                connected = false;
            }
            result.Add((app.AppName, connected));
        }
        return result;
    }

    /// <inheritdoc/>
    public IReadOnlyList<AiAppResult> ConnectAll()
    {
        var results = new List<AiAppResult>();
        if (!IsSupported)
        {
            return results;
        }

        try
        {
            CopyServer();
        }
        catch (IOException) when (File.Exists(InstalledServer))
        {
            // An AI app is using the installed copy right now; keep it, it is updated on a later start.
        }

        foreach (AiAppConfig app in AiAppFinder.ForCurrentUser().FindApps())
        {
            results.Add(Run(app, () => app.Connect(InstalledServer)));
        }
        return results;
    }

    /// <inheritdoc/>
    public IReadOnlyList<AiAppResult> DisconnectAll()
    {
        var results = new List<AiAppResult>();
        if (!IsSupported)
        {
            return results;
        }
        foreach (AiAppConfig app in AiAppFinder.ForCurrentUser().FindApps())
        {
            results.Add(Run(app, app.Disconnect));
        }
        return results;
    }

    /// <inheritdoc/>
    public void UpdateInstalledServer()
    {
        try
        {
            if (!IsSupported || !File.Exists(InstalledServer))
            {
                return;
            }
            var bundled = new FileInfo(BundledServer);
            var installed = new FileInfo(InstalledServer);
            if (bundled.Length != installed.Length || bundled.LastWriteTimeUtc > installed.LastWriteTimeUtc)
            {
                CopyServer();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An AI app may be running the old copy right now; the next start tries again.
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    private static void CopyServer()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(InstalledServer)!);
        File.Copy(BundledServer, InstalledServer, true);
    }

    private static AiAppResult Run(AiAppConfig app, Action action)
    {
        try
        {
            action();
            return new AiAppResult(app.AppName, true, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            return new AiAppResult(app.AppName, false, ex.Message);
        }
    }
}
