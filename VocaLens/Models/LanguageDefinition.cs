namespace VocaLens.Models;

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

internal enum ResourcePackageType
{
    Ocr,
    Dictionary,
    OfflineModel
}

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
