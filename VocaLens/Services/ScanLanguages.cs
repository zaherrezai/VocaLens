using VocaLens.Models;
using VocaLens.Services.Packages;
using VocaLens.Services.Translation;

namespace VocaLens.Services;

/// <summary>A language the scanner can read, with its OCR package.</summary>
internal sealed record ScanLanguage(string Name, string Code, string Pack, string Digest)
{
    internal ResourcePackageDefinition Package => LanguageRegistry.Default.Find(Code)!.OcrPackage!;
}

/// <summary>Scan languages and whether their OCR data is installed.</summary>
internal interface IScanLanguages
{
    /// <summary>The scan language that matches the chosen source language, or null.</summary>
    ScanLanguage? Current { get; }

    /// <summary>True when the OCR data of the language can be used offline.</summary>
    bool Available(ScanLanguage language);

    /// <summary>Makes sure the OCR data of a scan language is installed, downloading it when allowed.</summary>
    Task PrepareAsync(ScanLanguage language, bool download,
        IProgress<PackageProgress>? progress = null, CancellationToken cancellationToken = default);
}

/// <summary>Scan languages and whether their OCR data is installed.</summary>
internal sealed class ScanLanguages : IScanLanguages
{
    private readonly ScanLanguage[] all;
    private readonly ITranslationLanguages translationLanguages;
    private readonly IResourcePackageManager packages;

    public ScanLanguages(ILanguageRegistry languages, ITranslationLanguages translationLanguages,
        IResourcePackageManager packages)
    {
        this.translationLanguages = translationLanguages;
        this.packages = packages;
        all = languages.All
            .Where(language => language.OcrPackage != null)
            .Select(language => new ScanLanguage(language.Name, language.Code,
                Path.GetFileNameWithoutExtension(language.OcrPackage!.FileName), language.OcrPackage.Sha256))
            .ToArray();
    }

    /// <inheritdoc/>
    public ScanLanguage? Current
    {
        get
        {
            string source = translationLanguages.Current.SourceLanguage;
            return all.FirstOrDefault(language => language.Code == source);
        }
    }

    /// <inheritdoc/>
    public bool Available(ScanLanguage language)
    {
#if ANDROID
        return true;
#else
        if (language.Package.Bundled) return true;
        return packages.GetStateAsync(language.Package).GetAwaiter().GetResult().Status == PackageStatus.Installed;
#endif
    }

    /// <inheritdoc/>
    public async Task PrepareAsync(ScanLanguage language, bool download,
        IProgress<PackageProgress>? progress = null, CancellationToken cancellationToken = default)
    {
#if ANDROID
        await Task.CompletedTask;
#else
        PackageState state = await packages.GetStateAsync(language.Package, cancellationToken: cancellationToken);
        if (!download && state.Status != PackageStatus.Installed && !language.Package.Bundled)
            throw new FileNotFoundException("Download the scan language in Settings.");
        await packages.EnsureInstalledAsync(language.Package, progress, cancellationToken);
#endif
    }
}
