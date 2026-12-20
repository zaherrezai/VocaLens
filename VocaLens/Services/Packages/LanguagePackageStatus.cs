using VocaLens.Models;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Translation;

namespace VocaLens.Services.Packages;

/// <summary>
/// Answers "what is installed for this language pair?": the bilingual dictionary and the offline translation model.
/// Used by the scanner (target language menu) and by the settings page.
/// </summary>
internal interface ILanguagePackageStatus
{
    /// <summary>The bilingual dictionary package for the language pair, or null when there is none.</summary>
    ResourcePackageDefinition? DictionaryFor(LanguagePair pair);

    /// <summary>A readable name for a dictionary package, for example "German → Persian".</summary>
    string DictionaryName(ResourcePackageDefinition package);

    /// <summary>True when the dictionary can be used now (it comes with the app or is downloaded).</summary>
    bool IsDictionaryReady(ResourcePackageDefinition package);

    /// <summary>True when a one-language dictionary for this source language is installed and can be used.</summary>
    bool HasBuiltInSourceDictionary(string sourceLanguage);

    /// <summary>The one-language dictionary (word types, forms, definitions) of the source language, or null.</summary>
    ResourcePackageDefinition? SourceDictionaryFor(string sourceLanguage);

    /// <summary>Two lines for the user: dictionary state, then offline translation model state.</summary>
    Task<string> DescribeAsync(LanguagePair pair);
}

/// <inheritdoc cref="ILanguagePackageStatus"/>
internal sealed class LanguagePackageStatus(ILanguageRegistry languages, IOfflineTranslation offlineTranslation)
    : ILanguagePackageStatus
{
    /// <summary>Formats a size as KB or MB.</summary>
    internal static string FormatBytes(long bytes) => bytes >= 1024 * 1024
        ? $"{bytes / 1024d / 1024d:0.0} MB"
        : $"{Math.Max(1, bytes / 1024d):0.0} KB";

    /// <inheritdoc/>
    public ResourcePackageDefinition? DictionaryFor(LanguagePair pair) =>
        languages.Find(pair.SourceLanguage)?.Packages.FirstOrDefault(package =>
            package.Type == ResourcePackageType.Dictionary && package.TargetLanguage == pair.TargetLanguage);

    /// <inheritdoc/>
    public string DictionaryName(ResourcePackageDefinition package)
    {
        string? sourceName = languages.Find(package.SourceLanguage!)?.Name;
        // A one-language dictionary has no target language ("und").
        if (package.TargetLanguage == "und") return $"Kaikki / Wiktionary · {sourceName}";
        return $"{(package.Id == "dictionary-de-uk" ? "Kaikki / Wiktionary · " : "")}" +
            $"{sourceName} → {languages.Find(package.TargetLanguage!)?.Name}";
    }

    /// <inheritdoc/>
    public bool IsDictionaryReady(ResourcePackageDefinition package) =>
        package.Bundled || DictionaryPackageInstaller.IsInstalled(package);

    /// <inheritdoc/>
    public bool HasBuiltInSourceDictionary(string sourceLanguage)
    {
        var language = languages.Find(sourceLanguage);
        if (language == null) return false;
        foreach (var package in language.Packages)
        {
            bool isSourceDictionary = package.Type == ResourcePackageType.Dictionary && package.TargetLanguage == "und";
            if (!isSourceDictionary) continue;
            if (package.Bundled && AppFileExists(package.BundledAssetPath)) return true;
            if (DictionaryPackageInstaller.IsInstalled(package)) return true;
        }
        return false;
    }

    /// <inheritdoc/>
    public ResourcePackageDefinition? SourceDictionaryFor(string sourceLanguage) =>
        languages.Find(sourceLanguage)?.Packages.FirstOrDefault(package =>
            package.Type == ResourcePackageType.Dictionary && package.TargetLanguage == "und");

    /// <summary>Remembers which files inside the app were already checked.</summary>
    private readonly Dictionary<string, bool> appFileChecks = new();

    /// <summary>True when the file really is inside the installed app.</summary>
    private bool AppFileExists(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        if (appFileChecks.TryGetValue(path, out bool exists)) return exists;
        try
        {
            exists = FileSystem.Current.AppPackageFileExistsAsync(path).GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            exists = false;
        }
        appFileChecks[path] = exists;
        return exists;
    }

    /// <inheritdoc/>
    public async Task<string> DescribeAsync(LanguagePair pair)
    {
        var dictionary = DictionaryFor(pair);
        string dictionaryStatus = dictionary is { Bundled: true } ? UiLanguage.Get("Included in app")
            : dictionary != null ? UiLanguage.Get(DictionaryPackageInstaller.IsInstalled(dictionary) ? "Installed" : "Not downloaded")
            : HasBuiltInSourceDictionary(pair.SourceLanguage) ? "Kaikki · " + UiLanguage.Get("Installed")
            : UiLanguage.Get("No bilingual dictionary for this language pair");
#if WINDOWS
        if (pair.SourceLanguage == pair.TargetLanguage) return dictionaryStatus;
        if (offlineTranslation.ForCards(pair) is not { } translator)
            return $"{dictionaryStatus}\n{UiLanguage.Get("Select a model to translate cards with Ollama.")}";
        try
        {
            bool available = await translator.IsAvailableAsync(pair);
            return $"{dictionaryStatus}\nOllama · {UiLanguage.Get(available ? "Ready offline" : "The selected Ollama model is unavailable.")}";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return $"{dictionaryStatus}\n{UiLanguage.Get("Could not check offline models.")}";
        }
#else
        var model = offlineTranslation.Preferred(pair) ?? offlineTranslation.Providers.FirstOrDefault(provider => provider.Supports(pair));
        if (model == null) return $"{dictionaryStatus}\n{UiLanguage.Get("No offline model for this language pair")}";
        try
        {
            bool installed = await model.IsAvailableAsync(pair);
            return $"{dictionaryStatus}\n{model.Name} · {UiLanguage.Get(installed ? "Ready offline" : "Not downloaded")}";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return $"{dictionaryStatus}\n{UiLanguage.Get("Could not check offline models.")}";
        }
#endif
    }
}
