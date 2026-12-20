using System.IO.Compression;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace VocaLens.Services;

/// <summary>A newer app version found on GitHub releases.</summary>
internal sealed record AppUpdate(Version Version, Uri Download, long Size, string Sha256);

/// <summary>Finds, downloads and installs newer app versions.</summary>
internal interface IAppUpdates
{
    /// <summary>True on platforms where the app can update itself.</summary>
    bool Supported { get; }

    /// <summary>Looks for a newer release. Returns null when the app is up to date.</summary>
    Task<AppUpdate?> CheckAsync();

    /// <summary>Downloads the update and checks its SHA-256. Returns the file path.</summary>
    Task<string> DownloadAsync(AppUpdate update, IProgress<double> progress);

    /// <summary>Opens the downloaded installer or unpacks the Windows build. Returns false on failure.</summary>
    Task<bool> OpenInstallAsync(AppUpdate update, string path);

    /// <summary>On Windows, starts a newer installed version if one exists. Returns true when it did.</summary>
    Task<bool> OpenNewerInstalledVersionAsync();
}

/// <summary>Checks GitHub releases for a newer version, downloads and verifies it, and opens the installer.</summary>
internal sealed class AppUpdates : IAppUpdates
{
    private const string Repository = "zaherrezai/VocaLens";
    private const long MaxDownload = 1024L * 1024 * 1024;
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(30) };
    private static string Cache => Path.Combine(FileSystem.CacheDirectory, "updates");

    static AppUpdates()
    {
        Client.DefaultRequestHeaders.UserAgent.ParseAdd("VocaLens");
        Client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    private readonly IAppDiagnostics diagnostics;

    public AppUpdates(IAppDiagnostics diagnostics)
    {
        this.diagnostics = diagnostics;
    }

    /// <inheritdoc/>
    public bool Supported => OperatingSystem.IsAndroid() ||
        (OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64);

    /// <inheritdoc/>
    public async Task<AppUpdate?> CheckAsync()
    {
        if (!Supported) return null;
        var release = await Client.GetFromJsonAsync(
            $"https://api.github.com/repos/{Repository}/releases/latest", UpdateJsonContext.Default.UpdateRelease);
        if (release == null || !Version.TryParse(release.Tag?.TrimStart('v'), out var latest) ||
            GetRunningVersion() is not { } current)
            throw new InvalidDataException("The update version could not be read.");
        if (CompareVersions(latest, current) <= 0) return null;

        string file = OperatingSystem.IsAndroid()
            ? $"VocaLens-{latest}-Android.apk"
            : $"VocaLens-{latest}-Windows-x64.zip";
        var asset = release.Assets?.FirstOrDefault(candidate => candidate.Name == file);
        string url = $"https://github.com/{Repository}/releases/download/v{latest}/{file}";
        if (asset == null || asset.Url != url || asset.Size <= 0 || asset.Size > MaxDownload ||
            asset.Digest is not { Length: 71 } digest || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
            !digest[7..].All(Uri.IsHexDigit))
            throw new InvalidDataException("The update file or its checksum is unavailable.");
        return new(latest, new Uri(url), asset.Size, digest[7..]);
    }

    private static Version? GetRunningVersion()
    {
        // The Windows assembly version follows the release even when MAUI manifest metadata is stale.
        if (OperatingSystem.IsWindows()) return typeof(AppUpdates).Assembly.GetName().Version;
        return Version.TryParse(AppInfo.Current.VersionString, out var version) ? version : null;
    }

    private static int CompareVersions(Version left, Version right)
    {
        static Version WithMissingPartsAsZero(Version version) =>
            new(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));

        return WithMissingPartsAsZero(left).CompareTo(WithMissingPartsAsZero(right));
    }

    /// <inheritdoc/>
    public async Task<string> DownloadAsync(AppUpdate update, IProgress<double> progress)
    {
        Directory.CreateDirectory(Cache);
        string path = Path.Combine(Cache, Path.GetFileName(update.Download.LocalPath));
        if (File.Exists(path) && new FileInfo(path).Length == update.Size)
        {
            await using var saved = File.OpenRead(path);
            if (Matches(await SHA256.HashDataAsync(saved), update))
                return path;
        }

        string partial = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
            using var response = await Client.GetAsync(update.Download, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();
            await using var content = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total = 0;
            int reportedPercent = 0;
            await using (var file = File.Create(partial))
            {
                var buffer = new byte[128 * 1024];
                int read;
                while ((read = await content.ReadAsync(buffer, timeout.Token)) > 0)
                {
                    total += read;
                    if (total > update.Size) throw new InvalidDataException("The update exceeded its expected size.");
                    hash.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
                    int percent = (int)(100 * total / update.Size);
                    if (percent > reportedPercent)
                    {
                        reportedPercent = percent;
                        progress.Report(percent / 100d);
                    }
                }
            }
            if (total != update.Size || !Matches(hash.GetHashAndReset(), update))
                throw new InvalidDataException("The update checksum did not match.");
            File.Move(partial, path, overwrite: true);
            return path;
        }
        finally
        {
            File.Delete(partial);
        }
    }

    private static bool Matches(byte[] hash, AppUpdate update) =>
        Convert.ToHexString(hash).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public async Task<bool> OpenInstallAsync(AppUpdate update, string path)
    {
#if ANDROID
        var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("The app window is unavailable.");
        if (OperatingSystem.IsAndroidVersionAtLeast(26) && !activity.PackageManager!.CanRequestPackageInstalls())
        {
            using var settings = new Android.Content.Intent(Android.Provider.Settings.ActionManageUnknownAppSources,
                Android.Net.Uri.Parse($"package:{activity.PackageName}"));
            activity.StartActivity(settings);
            return false;
        }
        var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(activity, activity.PackageName + ".capture",
            new Java.IO.File(path));
        using var install = new Android.Content.Intent(Android.Content.Intent.ActionView);
        install.SetDataAndType(uri, "application/vnd.android.package-archive");
        install.AddFlags(Android.Content.ActivityFlags.GrantReadUriPermission);
        activity.StartActivity(install);
        await Task.CompletedTask;
        return true;
#elif WINDOWS
        return await Task.Run(() => InstallWindows(update, path));
#else
        await Task.CompletedTask;
        throw new PlatformNotSupportedException();
#endif
    }

#if WINDOWS
    private static string InstallRoot => Path.Combine(FileSystem.AppDataDirectory, "installed-updates");
    private static string ActiveVersionPath => Path.Combine(InstallRoot, "current-version");

    /// <inheritdoc/>
    public async Task<bool> OpenNewerInstalledVersionAsync()
    {
        try
        {
            if (!File.Exists(ActiveVersionPath) ||
                !Version.TryParse(await File.ReadAllTextAsync(ActiveVersionPath), out var installed) ||
                GetRunningVersion() is not { } current || CompareVersions(installed, current) <= 0)
                return false;
            string directory = Path.Combine(InstallRoot, installed.ToString());
            return await Task.Run(() => StartWindows(directory));
        }
        catch (Exception)
        {
            await diagnostics.RecordAsync(DiagnosticEvent.UpdateFailed);
            return false;
        }
    }

    private static bool InstallWindows(AppUpdate update, string archive)
    {
        string target = Path.Combine(InstallRoot, update.Version.ToString());
        string staging = Path.Combine(InstallRoot, Guid.NewGuid().ToString("N"));
        string executable = Path.Combine(target, "VocaLens.exe");
        Directory.CreateDirectory(InstallRoot);
        if (!File.Exists(executable))
        {
            try
            {
                using var zip = ZipFile.OpenRead(archive);
                if (zip.Entries.Sum(entry => entry.Length) > 2 * MaxDownload)
                    throw new InvalidDataException("The expanded update is too large.");
                zip.ExtractToDirectory(staging);
                if (!File.Exists(Path.Combine(staging, "VocaLens.exe")))
                    throw new InvalidDataException("The update is missing VocaLens.exe.");
                Directory.Move(staging, target);
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            }
        }
        if (!StartWindows(target)) return false;
        string marker = ActiveVersionPath + ".tmp";
        File.WriteAllText(marker, update.Version.ToString());
        File.Move(marker, ActiveVersionPath, overwrite: true);
        return true;
    }

    private static bool StartWindows(string directory)
    {
        string executable = Path.GetFullPath(Path.Combine(directory, "VocaLens.exe"));
        if (string.Equals(executable, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
            return false;

        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            executable)
        {
            WorkingDirectory = directory,
            UseShellExecute = true
        });
        if (process == null || !process.WaitForInputIdle(15000) || process.HasExited)
            throw new IOException("Windows could not start the new version.");
        return true;
    }
#else
    /// <inheritdoc/>
    public Task<bool> OpenNewerInstalledVersionAsync() => Task.FromResult(false);
#endif
}

/// <summary>A GitHub release as returned by the GitHub API.</summary>
internal sealed record UpdateRelease(
    [property: JsonPropertyName("tag_name")] string? Tag,
    [property: JsonPropertyName("assets")] UpdateAsset[]? Assets);

/// <summary>A file attached to a GitHub release.</summary>
internal sealed record UpdateAsset(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("browser_download_url")] string Url,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("digest")] string? Digest);

/// <summary>Source-generated JSON reader for GitHub release data.</summary>
[JsonSerializable(typeof(UpdateRelease))]
internal partial class UpdateJsonContext : JsonSerializerContext;
