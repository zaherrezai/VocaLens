namespace VocaLens.Services.Translation;

/// <summary>The chosen source and translation language.</summary>
internal interface ITranslationLanguages
{
    /// <summary>The scanned language and the translation language.</summary>
    LanguagePair Current { get; }

    /// <summary>Saves the source language (the language that is scanned).</summary>
    void SetSource(string code);

    /// <summary>Saves the translation language.</summary>
    void SetTarget(string code);
}

/// <summary>Keeps the chosen source and translation language in the app preferences.</summary>
internal sealed class TranslationLanguages : ITranslationLanguages
{
    private readonly IPreferences preferences;

    public TranslationLanguages(IPreferences preferences)
    {
        this.preferences = preferences;
    }

    /// <inheritdoc/>
    public LanguagePair Current => new(
        preferences.Get("translation.source", preferences.Get("scan.language", "de")),
        preferences.Get("translation.language", "fa"));

    /// <inheritdoc/>
    public void SetSource(string code) => preferences.Set("translation.source", code);

    /// <inheritdoc/>
    public void SetTarget(string code) => preferences.Set("translation.language", code);
}
