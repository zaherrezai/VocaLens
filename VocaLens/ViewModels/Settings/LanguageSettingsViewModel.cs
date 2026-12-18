using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Translation;
using VocaLens.ViewModels;

namespace VocaLens.ViewModels.Settings;

/// <summary>App language and the translation language pair (source and target).</summary>
internal sealed class LanguageSettingsViewModel : BaseViewModel
{
    private readonly SettingsWork work;
    private readonly LanguageDefinition[] sourceLanguages;
    private readonly LanguageDefinition[] targetLanguages;

    /// <summary>Reads the languages that can be translated from and to.</summary>
    private readonly ITranslationLanguages translationLanguages;

    internal LanguageSettingsViewModel(ILanguageRegistry languages, ITranslationLanguages translationLanguages, SettingsWork work)
    {
        this.work = work;
        this.translationLanguages = translationLanguages;
        sourceLanguages = languages.All.Where(language => language.Capabilities.HasFlag(LanguageCapability.TranslationSource)).ToArray();
        targetLanguages = languages.All.Where(language => language.Capabilities.HasFlag(LanguageCapability.TranslationTarget)).ToArray();
        InterfaceLanguageNames = UiLanguage.Codes.Select(code => languages.Find(code)?.Name ?? code).ToArray();
        work.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CanChangePair));
    }

    /// <summary>Raised after the app language changed.</summary>
    internal event EventHandler? InterfaceLanguageChanged;

    /// <summary>Raised after the source or target language changed. The argument is true when the source changed.</summary>
    internal event EventHandler<bool>? PairChanged;

    /// <summary>Names of the app languages.</summary>
    public string[] InterfaceLanguageNames { get; }

    /// <summary>The chosen app language. Changing it translates the whole app at once.</summary>
    public int InterfaceLanguageIndex
    {
        get => Array.IndexOf(UiLanguage.Codes, UiLanguage.Current);
        set
        {
            if (value < 0 || value == InterfaceLanguageIndex) return;
            Preferences.Default.Set("app.language", UiLanguage.Codes[value]);
            UiLanguage.Apply(Application.Current!);
            OnPropertyChanged(nameof(InterfaceLanguageIndex));
            OnPropertyChanged(nameof(Summary));
            InterfaceLanguageChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Names of the languages cards can be made from.</summary>
    public string[] SourceNames => sourceLanguages.Select(language => language.Name).ToArray();

    /// <summary>Names of the languages cards can be translated into.</summary>
    public string[] TargetNames => targetLanguages.Select(language => language.Name).ToArray();

    /// <summary>The chosen source language.</summary>
    public int SourceIndex
    {
        get => Array.FindIndex(sourceLanguages, language => language.Code == translationLanguages.Current.SourceLanguage);
        set
        {
            if (value < 0 || value == SourceIndex) return;
            if (work.IsBusy)
            {
                OnPropertyChanged(nameof(SourceIndex));
                return;
            }
            translationLanguages.SetSource(sourceLanguages[value].Code);
            OnPropertyChanged(nameof(SourceIndex));
            OnPropertyChanged(nameof(Summary));
            PairChanged?.Invoke(this, true);
        }
    }

    /// <summary>The chosen target language.</summary>
    public int TargetIndex
    {
        get => Array.FindIndex(targetLanguages, language => language.Code == translationLanguages.Current.TargetLanguage);
        set
        {
            if (value < 0 || value == TargetIndex) return;
            if (work.IsBusy)
            {
                OnPropertyChanged(nameof(TargetIndex));
                return;
            }
            translationLanguages.SetTarget(targetLanguages[value].Code);
            OnPropertyChanged(nameof(TargetIndex));
            OnPropertyChanged(nameof(Summary));
            PairChanged?.Invoke(this, false);
        }
    }

    /// <summary>The language pickers are locked while a download runs.</summary>
    public bool CanChangePair => work.IsIdle;

    /// <summary>Short line in the settings menu, for example "English · German → Persian".</summary>
    public string Summary =>
        $"{InterfaceLanguageNames.ElementAtOrDefault(InterfaceLanguageIndex)} · {SourceNames.ElementAtOrDefault(SourceIndex)} → {TargetNames.ElementAtOrDefault(TargetIndex)}";
}
