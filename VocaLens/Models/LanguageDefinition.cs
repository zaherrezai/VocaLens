namespace VocaLens.Models;

/// <summary>What the app can do with a language (scan, translate from, translate to …).</summary>
[Flags]
internal enum LanguageCapability
{
    None = 0,
    Interface = 1,
    Ocr = 2,
    TranslationSource = 4,
    TranslationTarget = 8,
    Dictionary = 16,
    OfflineModel = 32
}

/// <summary>Kind of downloadable package (OCR data, dictionary …).</summary>
internal enum ResourcePackageType
{
    Ocr,
    Dictionary,
    OfflineModel
}

/// <summary>A downloadable package: where it comes from, its size and checksum.</summary>
internal sealed record ResourcePackageDefinition(
    string Id,
    ResourcePackageType Type,
    string Version,
    string FileName,
    string? Url,
    string Sha256,
    long? SizeBytes = null,
    bool Bundled = false,
    string? SourceLanguage = null,
    string? TargetLanguage = null,
    string? BundledAssetPath = null);

/// <summary>A supported language with its name, direction, capabilities and packages.</summary>
internal sealed record LanguageDefinition(
    string Code,
    string Name,
    string Culture,
    bool RightToLeft,
    LanguageCapability Capabilities,
    ResourcePackageDefinition[] Packages)
{
    internal ResourcePackageDefinition? OcrPackage => Packages.FirstOrDefault(x => x.Type == ResourcePackageType.Ocr);
}
