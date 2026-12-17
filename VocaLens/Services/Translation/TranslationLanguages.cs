namespace VocaLens.Services.Translation;

/// <summary>The chosen source and translation language.</summary>
internal static class TranslationLanguages
{
    internal static LanguagePair Current => new(
        Preferences.Default.Get("translation.source", Preferences.Default.Get("scan.language", "de")),
        Preferences.Default.Get("translation.language", "fa"));

    /// <summary>Saves the source language (the language that is scanned).</summary>
    internal static void SetSource(string code) => Preferences.Default.Set("translation.source", code);
    /// <summary>Saves the translation language.</summary>
    internal static void SetTarget(string code) => Preferences.Default.Set("translation.language", code);
}
