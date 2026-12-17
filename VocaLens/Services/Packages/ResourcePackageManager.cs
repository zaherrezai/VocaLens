using System.Security.Cryptography;
using VocaLens.Models;

namespace VocaLens.Services.Packages;

/// <summary>Whether a package is missing, downloading, installed or broken.</summary>
internal enum PackageStatus
{
    NotInstalled,
    Installed,
    Corrupt
}

/// <summary>Current state of a package on disk.</summary>
internal sealed record PackageState(PackageStatus Status, string Path, long Bytes);

/// <summary>Download progress of a package.</summary>
internal sealed record PackageProgress(long BytesReceived, long? TotalBytes)
{
    internal double? Percentage => TotalBytes > 0 ? BytesReceived * 100d / TotalBytes.Value : null;
}

/// <summary>Downloads, verifies and removes resource packages (OCR data, dictionaries).</summary>
internal interface IResourcePackageManager
{
    Task<PackageState> GetStateAsync(ResourcePackageDefinition package, bool verifyHash = false,
        CancellationToken cancellationToken = default);
    Task<string> EnsureInstalledAsync(ResourcePackageDefinition package, IProgress<PackageProgress>? progress = null,
        CancellationToken cancellationToken = default);
    Task RemoveAsync(ResourcePackageDefinition package);
}

/// <summary>Stores resource packages under the app data folder and checks their SHA-256.</summary>
internal sealed class ResourcePackageManager : IResourcePackageManager
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(10) };
    internal static readonly ResourcePackageManager Default = new();

    internal static string RootPath => Path.Combine(FileSystem.AppDataDirectory, "packages");

    /// <summary>The file path where a package is stored.</summary>
    internal static string GetPackagePath(ResourcePackageDefinition package)
    {
        string type = package.Type switch
        {
            ResourcePackageType.Ocr => "ocr",
            ResourcePackageType.Dictionary => "dictionaries",
            _ => "models"
        };
        return Path.Combine(RootPath, type, package.Id, package.Version, package.FileName);
    }

    /// <inheritdoc/>
    public async Task<PackageState> GetStateAsync(ResourcePackageDefinition package, bool verifyHash = false,
        CancellationToken cancellationToken = default)
    {
        string path = GetPackagePath(package);
        if (!File.Exists(path)) return new(PackageStatus.NotInstalled, path, 0);
        var info = new FileInfo(path);
        if (info.Length == 0 || package.SizeBytes is > 0 && info.Length != package.SizeBytes)
            return new(PackageStatus.Corrupt, path, info.Length);
        if (verifyHash && !string.IsNullOrWhiteSpace(package.Sha256) &&
            !await HasExpectedHashAsync(path, package.Sha256, cancellationToken))
            return new(PackageStatus.Corrupt, path, info.Length);
        return new(PackageStatus.Installed, path, info.Length);
    }

    /// <inheritdoc/>
    public async Task<string> EnsureInstalledAsync(ResourcePackageDefinition package,
        IProgress<PackageProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        PackageState current = await GetStateAsync(package, verifyHash: true, cancellationToken);
        if (current.Status == PackageStatus.Installed) return current.Path;

        string path = current.Path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string partial = path + ".partial";
        try
        {
            if (package.Bundled)
            {
                using Stream source = await FileSystem.OpenAppPackageFileAsync(package.BundledAssetPath ?? package.FileName);
                await WriteStreamAsync(source, partial, source.CanSeek ? source.Length : null, progress, cancellationToken);
            }
            else
            {
                if (!Uri.TryCreate(package.Url, UriKind.Absolute, out Uri? uri))
                    throw new InvalidOperationException($"Package {package.Id} has no download URL.");
                using HttpResponseMessage response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();
                using Stream source = await response.Content.ReadAsStreamAsync(cancellationToken);
                await WriteStreamAsync(source, partial, response.Content.Headers.ContentLength, progress, cancellationToken);
            }

            if (!string.IsNullOrWhiteSpace(package.Sha256) &&
                !await HasExpectedHashAsync(partial, package.Sha256, cancellationToken))
                throw new InvalidDataException($"Package {package.Id} failed SHA-256 verification.");
            File.Move(partial, path, true);
            return path;
        }
        catch
        {
            if (File.Exists(partial)) File.Delete(partial);
            throw;
        }
    }

    /// <inheritdoc/>
    public Task RemoveAsync(ResourcePackageDefinition package)
    {
        string path = GetPackagePath(package);
        if (File.Exists(path)) File.Delete(path);
        string? directory = Path.GetDirectoryName(path);
        if (directory != null && Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
            Directory.Delete(directory);
        return Task.CompletedTask;
    }

    private static async Task WriteStreamAsync(Stream source, string destination, long? total,
        IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
    {
        await using var target = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None,
            81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] buffer = new byte[81920];
        long received = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            received += read;
            progress?.Report(new(received, total));
        }
        await target.FlushAsync(cancellationToken);
    }

    private static async Task<bool> HasExpectedHashAsync(string path, string expected,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).Equals(expected, StringComparison.OrdinalIgnoreCase);
    }
}
