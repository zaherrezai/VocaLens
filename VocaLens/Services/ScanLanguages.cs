using VocaLens.Models;
using VocaLens.Services.Packages;
using VocaLens.Services.Translation;

namespace VocaLens.Services;

internal sealed record ScanLanguage(string Name, string Code, string Pack, string Digest)
{
    internal ResourcePackageDefinition Package => LanguageRegistry.Default.Find(Code)!.OcrPackage!;
}

internal static class ScanLanguages
{
    internal static readonly ScanLanguage[] All = LanguageRegistry.Default.All
        .Where(x => x.OcrPackage != null)
        .Select(x => new ScanLanguage(x.Name, x.Code,
            Path.GetFileNameWithoutExtension(x.OcrPackage!.FileName), x.OcrPackage.Sha256))
        .ToArray();
    internal static ScanLanguage German => All.First(x => x.Code == "de");
    internal static ScanLanguage? Current => All.FirstOrDefault(x => x.Code == TranslationLanguages.Current.SourceLanguage);
    internal static string DirectoryPath => Path.GetDirectoryName(ResourcePackageManager.GetPackagePath(German.Package))!;

    internal static bool Available(ScanLanguage language) // Checks offline availability
    {
#if ANDROID
        return true;
#else
        if (language.Package.Bundled) return true;
        return ResourcePackageManager.Default.GetStateAsync(language.Package).GetAwaiter().GetResult().Status == PackageStatus.Installed;
#endif
    }

    internal static async Task PrepareAsync(ScanLanguage language, bool download,
        IProgress<PackageProgress>? progress = null, CancellationToken cancellationToken = default) // Installs verified OCR data
    {
#if ANDROID
        await Task.CompletedTask;
#else
        PackageState state = await ResourcePackageManager.Default.GetStateAsync(language.Package,
            cancellationToken: cancellationToken);
        if (!download && state.Status != PackageStatus.Installed && !language.Package.Bundled)
            throw new FileNotFoundException("Download the scan language in Settings.");
        await ResourcePackageManager.Default.EnsureInstalledAsync(language.Package, progress, cancellationToken);
#endif
    }
}
