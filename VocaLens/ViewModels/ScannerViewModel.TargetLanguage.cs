using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Translation;

namespace VocaLens.ViewModels;

/// <summary>Scanner, part 3: the target language button and its menu.</summary>
internal partial class ScannerViewModel
{
    /// <summary>Languages cards can be translated into.</summary>
    internal LanguageDefinition[] TargetLanguages =>
        languages.All.Where(language => language.Capabilities.HasFlag(LanguageCapability.TranslationTarget)).ToArray();

    /// <summary>Code of the language that is scanned, for example "de".</summary>
    internal string SourceLanguageCode => translationLanguages.Current.SourceLanguage;

    /// <summary>Code of the translation language, for example "fa".</summary>
    internal string TargetLanguageCode => translationLanguages.Current.TargetLanguage;

    /// <summary>Text of the target language button: the code on phones, with a caption on Windows.</summary>
    internal string TargetButtonText
    {
        get
        {
            string code = TargetLanguageCode.ToUpperInvariant();
            return OperatingSystem.IsWindows() ? $"{UiLanguage.Get("Target language")} · {code}" : code;
        }
    }

    /// <summary>What is installed for the current language pair (dictionary and offline model).</summary>
    internal Task<string> DescribeTargetLanguageAsync() => packageStatus.DescribeAsync(translationLanguages.Current);

    /// <summary>Changes the target language and shows what is installed for the new pair in the status line.</summary>
    internal async Task SetTargetLanguageAsync(LanguageDefinition target)
    {
        translationLanguages.SetTarget(target.Code);
        StatusMessage = $"{target.Name} · {await DescribeTargetLanguageAsync()}";
    }
}
