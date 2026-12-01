using VocaLens.Models;

namespace VocaLens.Services;

internal interface ILanguageRegistry
{
    LanguageDefinition[] All { get; }
    LanguageDefinition? Find(string code);
}

internal sealed class LanguageRegistry : ILanguageRegistry
{
#if WINDOWS
    private const LanguageCapability WindowsOnlyOcr = LanguageCapability.Ocr;
#else
    private const LanguageCapability WindowsOnlyOcr = LanguageCapability.None;
#endif
    private const string TesseractBaseUrl =
        "https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/87416418657359cb625c412a48b6e1d6d41c29bd/";

    private static ResourcePackageDefinition Ocr(string code, string pack, string digest, bool bundled = false) =>
        new($"ocr-tesseract-{code}", ResourcePackageType.Ocr, "8741641865", $"{pack}.traineddata",
            bundled ? null : TesseractBaseUrl + pack + ".traineddata", digest, Bundled: bundled,
            SourceLanguage: code, BundledAssetPath: bundled ? $"tessdata/{pack}.traineddata" : null);

    private static readonly ResourcePackageDefinition SampleGermanPersian =
        new("dictionary-sample-de-fa", ResourcePackageType.Dictionary, "1", "sample-de-fa.jsonl", null, "",
            Bundled: true, SourceLanguage: "de", TargetLanguage: "fa",
            BundledAssetPath: "dictionaries/sample-de-fa.jsonl");

    private static readonly ResourcePackageDefinition GermanUkrainian =
        new("dictionary-de-uk", ResourcePackageType.Dictionary, "1", "vocalens-de-uk-v1.jsonl.gz",
            "https://raw.githubusercontent.com/zaherrezai/VocaLens/39a0c518bde6a6121f6be50bad11c09436b6725d/language-packs/vocalens-de-uk-v1.jsonl.gz",
            "5f4ffdc4c4f4fa178a07664a6c4abc8b7cda86073526ecb7cb813fcc902dba2e", 763487,
            SourceLanguage: "de", TargetLanguage: "uk");

    internal static readonly LanguageRegistry Default = new();

    public LanguageDefinition[] All { get; } =
    [
        new("de", "Deutsch", "de-DE", false,
            LanguageCapability.Interface | LanguageCapability.Ocr | LanguageCapability.TranslationSource | LanguageCapability.TranslationTarget,
            [Ocr("de", "deu", "", true), SampleGermanPersian, GermanUkrainian]),
        new("en", "English", "en-US", false,
            LanguageCapability.Interface | LanguageCapability.Ocr | LanguageCapability.TranslationSource | LanguageCapability.TranslationTarget,
            [Ocr("en", "eng", "7D4322BD2A7749724879683FC3912CB542F19906C83BCC1A52132556427170B2")]),
        new("fa", "فارسی", "fa-IR", true,
            LanguageCapability.Interface | LanguageCapability.TranslationSource | LanguageCapability.TranslationTarget | WindowsOnlyOcr,
#if WINDOWS
            [Ocr("fa", "fas", "DB1C0A91208AFF00D3CF1ED2C1D23F76419AFD5F024688B4F71ADC3F2CE4A505")]
#else
            []
#endif
        ),
        new("uk", "Українська", "uk-UA", false,
            LanguageCapability.Interface | LanguageCapability.TranslationSource | LanguageCapability.TranslationTarget | WindowsOnlyOcr,
#if WINDOWS
            [Ocr("uk", "ukr", "D59E53E2BDED32F4445F124B4B00240FCAC7E8044C003AB822CCB94F0B3DB59B")]
#else
            []
#endif
        ),
        new("tr", "Türkçe", "tr-TR", false,
            LanguageCapability.Interface | LanguageCapability.Ocr | LanguageCapability.TranslationSource | LanguageCapability.TranslationTarget,
            [Ocr("tr", "tur", "7393381111E1152420FC4092CB44EEF4237580D21B92BF30D7D221AAD192C6B7")]),
        new("fr", "Français", "fr-FR", false,
            LanguageCapability.Ocr | LanguageCapability.TranslationSource | LanguageCapability.TranslationTarget,
            [Ocr("fr", "fra", "CED037562E8C80C13122DECE28DD477D399AF80911A28791A66A63AC1E3445CA")]),
        new("it", "Italiano", "it-IT", false,
            LanguageCapability.Ocr | LanguageCapability.TranslationSource | LanguageCapability.TranslationTarget,
            [Ocr("it", "ita", "B8F89E1E785118DAC4D51AE042C029A64EDB5C3EE42EF73027A6D412748D8827")]),
        new("es", "Español", "es-ES", false,
            LanguageCapability.Ocr | LanguageCapability.TranslationSource | LanguageCapability.TranslationTarget,
            [Ocr("es", "spa", "6F2E04D02774A18F01BED44B1111F2CD7F3BA7AC9DC4373CD3F898A40EA6B464")]),
        new("ar", "العربية", "ar-SA", true,
            LanguageCapability.TranslationSource | LanguageCapability.TranslationTarget | WindowsOnlyOcr,
#if WINDOWS
            [Ocr("ar", "ara", "E3206D3DC87FD50C24A0FB9F01838615911D25168F4E64415244B67D2BB3E729")]
#else
            []
#endif
        )
    ];

    public LanguageDefinition? Find(string code) =>
        All.FirstOrDefault(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
}
