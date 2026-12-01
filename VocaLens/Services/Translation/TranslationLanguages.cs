namespace VocaLens.Services.Translation;

internal static class TranslationLanguages
{
    internal static LanguagePair Current => new(
        Preferences.Default.Get("translation.source", Preferences.Default.Get("scan.language", "de")),
        Preferences.Default.Get("translation.language", "fa"));

    internal static void SetSource(string code) => Preferences.Default.Set("translation.source", code);
    internal static void SetTarget(string code) => Preferences.Default.Set("translation.language", code);
}
