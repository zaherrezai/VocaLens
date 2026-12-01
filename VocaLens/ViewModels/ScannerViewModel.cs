using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Input;
using VocaLens.Services;
using VocaLens.Models;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Translation;

namespace VocaLens.ViewModels;

internal partial class ScannerViewModel : BaseViewModel
{
    private string _extractedText = string.Empty;
    private ImageSource? _selectedImage;
    private bool _areCardsVisible;
    private bool _isPhraseMode;
    private bool _isEnriching;
    private string _providerStatus = string.Empty;
    private string _geminiResultJson = string.Empty;
    private string _selectedProvider = "Google Gemini";
    private CancellationTokenSource? _geminiCancellation;

    public ScannerViewModel() // Sets up commands
    {
        SelectImageCommand = new RelayCommand(SelectImage);
        SelectWordModeCommand = new RelayCommand(SelectWordMode);
        SelectPhraseModeCommand = new RelayCommand(SelectPhraseMode);
        ToggleTokenCommand = new RelayCommand(ToggleToken);
        AddSelectionCommand = new RelayCommand(AddSelection);
        RemoveSelectionCommand = new RelayCommand(RemoveSelection);
        CreateCardsCommand = new RelayCommand(CreateCardsAsync);
        ToggleCardsCommand = new RelayCommand(ToggleCards);
        CancelGeminiCommand = new RelayCommand(CancelGemini);
        RestoreLibrary();
        AiSettings settings = ReadSettings();
        var provider = Preferences.Default.Get("ai.provider", settings.Provider);
        if (Providers.Contains(provider)) _selectedProvider = provider;
    }

    public ICommand SelectImageCommand { get; }
    public ICommand SelectWordModeCommand { get; }
    public ICommand SelectPhraseModeCommand { get; }
    public ICommand ToggleTokenCommand { get; }
    public ICommand AddSelectionCommand { get; }
    public ICommand RemoveSelectionCommand { get; }
    public ICommand CreateCardsCommand { get; }
    public ICommand ToggleCardsCommand { get; }
    public ICommand CancelGeminiCommand { get; }
    public IReadOnlyList<string> Providers { get; } = new[] { "Google Gemini", "OpenAI", "Custom" };
    public string SelectedProvider
    {
        get => _selectedProvider;
        set
        {
            if (IsEnriching || !Providers.Contains(value) || _selectedProvider == value) return;
            _selectedProvider = value;
            Preferences.Default.Set("ai.provider", value);
            OnPropertyChanged(nameof(SelectedModel));
            OnPropertyChanged(nameof(SelectedProvider));
            ProviderStatus = $"{value} selected.";
        }
    }

    public ObservableCollection<WordToken> Words { get; } = new();
    public ObservableCollection<SelectionItem> SelectionBasket { get; } = new();
    public ObservableCollection<CardDraft> CardDrafts { get; } = new();
    private string? currentScanFolder;
    internal List<string> FolderNames { get; } = JsonSerializer.Deserialize<List<string>>(Preferences.Default.Get("library.folders", "[]")) ?? [];

    internal void ForgetFolder(string name) // Saves folder removal
    {
        SaveLibrary();
        FolderNames.RemoveAll(folder => folder.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (string.Equals(currentScanFolder, name, StringComparison.OrdinalIgnoreCase)) currentScanFolder = null;
        Preferences.Default.Set("library.folders", JsonSerializer.Serialize(FolderNames));
    }

    internal bool AddFolder(string name) // Saves an empty or populated folder
    {
        if (FolderNames.Contains(name, StringComparer.OrdinalIgnoreCase)) return false;
        FolderNames.Add(name);
        Preferences.Default.Set("library.folders", JsonSerializer.Serialize(FolderNames));
        return true;
    }

    public ObservableCollection<CardDraft> Library { get; } = new();
    private bool libraryReadable = true;
    private void RestoreLibrary() // Loads saved cards
    {
        try
        {
            foreach (var card in CardLibrary.Load()) Library.Add(card);
        }
        catch (Exception)
        {
            libraryReadable = false;
            ProviderStatus = "Could not open the saved library. Changes will stay in this session.";
        }
    }

    internal void SaveLibrary() // Saves the card collection
    {
        if (!libraryReadable) return;
        try
        {
            CardLibrary.Save(Library);
        }
        catch (Exception)
        {
            ProviderStatus = "Could not save cards on this device.";
        }
    }

    public string CardsJson => JsonSerializer.Serialize(
        CardDrafts,
        new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        });
    public bool IsEnriching
    {
        get => _isEnriching;
        set
        {
            if (_isEnriching == value) return;
            _isEnriching = value;
            OnPropertyChanged(nameof(IsEnriching));
            OnPropertyChanged(nameof(CanEnrich));
        }
    }
    public bool CanEnrich => !IsEnriching;
    public string ProviderStatus
    {
        get => _providerStatus;
        set
        {
            if (_providerStatus == value) return;
            _providerStatus = value;
            OnPropertyChanged(nameof(ProviderStatus));
        }
    }
    public string GeminiResultJson
    {
        get => _geminiResultJson;
        set
        {
            if (_geminiResultJson == value) return;
            _geminiResultJson = value;
            OnPropertyChanged(nameof(GeminiResultJson));
        }
    }

    public string ExtractedText
    {
        get => _extractedText;
        set
        {
            _extractedText = value;
            OnPropertyChanged(nameof(ExtractedText));
        }
    }

    public ImageSource? SelectedImage
    {
        get => _selectedImage;
        set
        {
            _selectedImage = value;
            OnPropertyChanged(nameof(SelectedImage));
        }
    }

    public bool AreCardsVisible
    {
        get => _areCardsVisible;
        set
        {
            if (_areCardsVisible == value) return;
            _areCardsVisible = value;
            OnPropertyChanged(nameof(AreCardsVisible));
        }
    }

    public bool IsWordMode => !_isPhraseMode;
    public bool IsPhraseMode => _isPhraseMode;
    public string AddButtonText => _isPhraseMode ? "Add Phrase" : "Add Words";

    public async Task SelectImage() // Reads text from an image
    {
        var source = ScanLanguages.Current;
        if (source == null)
        {
            ProviderStatus = UiLanguage.Get("Image recognition is unavailable for this source language");
            return;
        }
        try
        {
#if ANDROID
            var photo = await ((MainActivity)Platform.CurrentActivity!).PickPhoto();
            if (photo is { } picked)
            {
                using var image = picked.Content;
                await ScanStream(image, picked.Name, source);
            }
#else
            var file = await FilePicker.Default.PickAsync(new PickOptions { FileTypes = FilePickerFileType.Images });
            if (file != null) await ScanImage(file);
#endif
        }
        catch (OperationCanceledException) { }
        catch (Exception) { ProviderStatus = "Could not read this image. Try a JPEG or PNG."; }
    }

    internal async Task ScanImage(FileResult file) // Opens a picked photo
    {
        var source = ScanLanguages.Current;
        if (source == null)
        {
            ProviderStatus = UiLanguage.Get("Image recognition is unavailable for this source language");
            return;
        }
        using var stream = await file.OpenReadAsync();
        await ScanStream(stream, Path.GetFileNameWithoutExtension(file.FileName), source);
    }

    private async Task ScanStream(Stream stream, string stem, ScanLanguage language) // Loads the recognized words
    {
        var scan = await ImageScanner.ReadAsync(stream, language);
        string name = $"{(string.IsNullOrWhiteSpace(stem) ? "Scan" : stem)} · {DateTime.Now:g}";
        currentScanFolder = name;
        int suffix = 2;
        while (!AddFolder(currentScanFolder)) currentScanFolder = $"{name} ({suffix++})";
        LoadWords(string.Empty);
        ScanWidth = scan.Width;
        ScanHeight = scan.Height;
        foreach (var word in scan.Words)
        {
            word.IsPhraseMode = IsPhraseMode;
            Words.Add(word);
        }
        ExtractedText = scan.Text;
        SelectedImage = ImageSource.FromStream(() => new MemoryStream(scan.Pixels, false));
        OnPropertyChanged(nameof(HasScan));
    }

    public int ScanWidth { get; private set; }
    public int ScanHeight { get; private set; }
    public bool HasScan => ScanWidth > 0;

    internal void LoadWords(string text) // Creates words in text order
    {
        Words.Clear();
        SelectionBasket.Clear();
        CardDrafts.Clear();
        GeminiResultJson = string.Empty;
        AreCardsVisible = false;

        int index = 0;
        foreach (Match match in Regex.Matches(text, @"\p{L}+"))
        {
            Words.Add(new WordToken(match.Value, index++, match.Index, match.Length));
        }
    }

    private void SelectWordMode() // Opens word selection
    {
        SetMode(false);
    }

    private void SelectPhraseMode() // Opens phrase selection
    {
        SetMode(true);
    }

    private void SetMode(bool phraseMode) // Changes selection mode
    {
        if (_isPhraseMode == phraseMode) return;
        _isPhraseMode = phraseMode;
        OnPropertyChanged(nameof(IsWordMode));
        OnPropertyChanged(nameof(IsPhraseMode));
        OnPropertyChanged(nameof(AddButtonText));

        foreach (WordToken word in Words)
        {
            word.IsPhraseMode = phraseMode;
        }
    }

    private void ToggleToken(object? value) // Toggles the current choice
    {
        if (value is not WordToken word) return;

        if (_isPhraseMode)
        {
            word.IsPhraseSelected = !word.IsPhraseSelected;
        }
        else if (!word.IsInWordBasket)
        {
            word.IsWordSelected = !word.IsWordSelected;
        }
    }

    private void AddSelection() // Adds the current choice
    {
        if (_isPhraseMode)
        {
            AddPhrase();
        }
        else
        {
            AddWords();
        }
    }

    private void AddWords() // Adds separate words
    {
        var existing = SelectionBasket.Where(item => item.CardType == CardType.Word)
            .Select(item => CardIdentity.Normalize(item.Text)).ToHashSet(StringComparer.Ordinal);
        foreach (WordToken word in Words.Where(word => word.IsWordSelected).OrderBy(word => word.Index))
        {
            if (existing.Add(CardIdentity.Normalize(word.Text)))
            {
                SelectionBasket.Add(SelectionItem.FromWord(word));
                word.IsInWordBasket = true;
            }
            word.IsWordSelected = false;
        }
    }

    private void AddPhrase() // Adds one phrase
    {
        WordToken[] words = Words
            .Where(word => word.IsPhraseSelected)
            .OrderBy(word => word.Index)
            .ToArray();

        if (words.Length <= 1) return;

        var phrase = new SelectedPhrase(words);
        if (SelectionBasket.Any(item => item.CardType == CardType.Phrase &&
            CardIdentity.Normalize(item.Text) == CardIdentity.Normalize(phrase.Text)))
        {
            foreach (var word in words) word.IsPhraseSelected = false;
            return;
        }
        SelectionBasket.Add(SelectionItem.FromPhrase(phrase));
        foreach (WordToken word in words)
        {
            word.IsInPhraseBasket = true;
            word.IsPhraseSelected = false;
        }
    }

    private void RemoveSelection(object? value) // Removes a basket item
    {
        if (IsEnriching || value is not SelectionItem item) return;

        SelectionBasket.Remove(item);
        if (item.Draft is { } draft)
        {
            var remaining = SelectionBasket.FirstOrDefault(entry => entry.Draft == draft);
            if (remaining != null) remaining.CreatedHere |= item.CreatedHere;
            else
            {
                CardDrafts.Remove(draft);
                if (item.CreatedHere)
                {
                    Library.Remove(draft);
                    SaveLibrary();
                }
                OnPropertyChanged(nameof(CardsJson));
            }
        }
        if (item.Word != null)
        {
            item.Word.IsInWordBasket = false;
        }

        if (item.Phrase != null)
        {
            foreach (WordToken word in item.Phrase.Words)
            {
                word.IsInPhraseBasket = SelectionBasket.Any(entry => entry.Phrase?.Words.Contains(word) == true);
            }
        }
    }

    private Task CreateCardsAsync() => CreateCardsAsync(SelectionBasket.ToArray(), fromScan: true);

    internal Task CreateTextCardAsync(string text) => CreateCardsAsync([SelectionItem.FromText(text)], fromScan: false);

    private async Task CreateCardsAsync(SelectionItem[] items, bool fromScan)
    {
        if (IsEnriching) return;
        if (items.Length == 0)
        {
            ProviderStatus = UiLanguage.Get("Add words to the selection first");
            return;
        }

        var pair = TranslationLanguages.Current;
        IsEnriching = true;
        using var cancellation = new CancellationTokenSource();
        _geminiCancellation = cancellation;
        try
        {
            PrepareCardDrafts(pair, items, fromScan);
            var batch = CardDrafts.ToArray();
            if (batch.Length > 0)
            {
                string? onlineFailure = await TryEnrichOnlineAsync(batch, pair.SourceLanguage, pair.TargetLanguage,
                    fromScan ? ExtractedText : "", cancellation.Token);
                if (onlineFailure == null)
                {
                    ProviderStatus = $"{UiLanguage.Get("Cards completed online")} · {batch.Length}";
                }
                else
                {
                    ProviderStatus = $"{onlineFailure} · {UiLanguage.Get("Trying offline")}";
                    var (dictionary, translated) = await FillCardsOfflineAsync(batch, pair, cancellation.Token);
                    ProviderStatus = $"{onlineFailure} · {UiLanguage.Get("Translated offline")} {dictionary + translated}/{batch.Length}";
                    if (translated > 0) ProviderStatus += $" · {UiLanguage.Get("Translation only")} {translated}";
                    if (dictionary + translated < batch.Length)
                        ProviderStatus += $" · {UiLanguage.Get("Some cards need a translation")}";
                }
            }
            else ProviderStatus = UiLanguage.Get("Selected cards already have translations");

            foreach (var item in items) item.CreatedHere = false;
        }
        catch (OperationCanceledException)
        {
            ProviderStatus = UiLanguage.Get("Request cancelled");
        }
        finally
        {
            SaveLibrary();
            AreCardsVisible = true;
            OnPropertyChanged(nameof(CardsJson));
            _geminiCancellation = null;
            IsEnriching = false;
        }
    }

    private void PrepareCardDrafts(LanguagePair pair, SelectionItem[] items, bool fromScan)
    {
        CardDrafts.Clear();
        foreach (var item in items)
        {
            var matches = Library.Where(existing => CardIdentity.Matches(existing, item.CardType,
                pair.SourceLanguage, pair.TargetLanguage, item.Text)).ToArray();
            var card = matches.Length == 0 ? null : CardIdentity.Best(matches);
            if (card == null)
            {
                card = new CardDraft(item.CardType, item.Text, item.Word != null ? [item.Word.Index]
                    : item.Phrase?.Words.Select(word => word.Index).ToArray() ?? []);
                card.SourceLanguage = pair.SourceLanguage;
                card.TranslationLanguage = pair.TargetLanguage;
                Library.Add(card);
                item.CreatedHere = true;
            }
            if (fromScan && currentScanFolder != null && !card.ScanFolders.Contains(currentScanFolder))
                card.ScanFolders.Add(currentScanFolder);
            item.Draft = card;
            if (string.IsNullOrWhiteSpace(card.Translation) && !CardDrafts.Contains(card)) CardDrafts.Add(card);
        }
    }

    private static async Task<(int Dictionary, int Model)> FillCardsOfflineAsync(CardDraft[] batch, LanguagePair pair,
        CancellationToken cancellationToken)
    {
        int dictionaryMatches = 0;
        int offlineMatches = 0;
        var translator = OfflineTranslation.Preferred(pair);
        foreach (var card in batch)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (card.CardType == CardType.Word)
            {
                IReadOnlyList<DictionaryEntry> matches = [];
                try
                {
                    matches = await SqliteDictionaryService.Default.LookupAsync(
                        new(card.OriginalText, pair.SourceLanguage, pair.TargetLanguage, 1), cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
                DictionaryEntry? match = matches.FirstOrDefault();
                DictionarySense? sense = match?.Senses.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Translation));
                if (match != null && sense != null)
                {
                    card.Lemma ??= match.Lemma ?? match.Headword;
                    card.PartOfSpeech ??= match.PartOfSpeech;
                    card.Translation = sense.Translation;
                    card.Definition ??= sense.Definition;
                    card.GrammarNotes ??= sense.Grammar;
                    if (card.Examples.Count == 0) card.Examples = sense.Examples.ToList();
                    if (card.Synonyms.Count == 0) card.Synonyms = sense.Synonyms.ToList();
                    if (card.Antonyms.Count == 0) card.Antonyms = sense.Antonyms.ToList();
                    dictionaryMatches++;
                }
            }
            if (translator != null && string.IsNullOrWhiteSpace(card.Translation))
            {
                try
                {
                    if (await translator.IsAvailableAsync(pair, cancellationToken))
                    {
                        var result = await translator.TranslateAsync(new(card.OriginalText, pair), cancellationToken);
                        if (!string.IsNullOrWhiteSpace(result.Text))
                        {
                            card.Translation = result.Text;
                            offlineMatches++;
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { System.Diagnostics.Debug.WriteLine(ex); }
            }
        }
        return (dictionaryMatches, offlineMatches);
    }

    private void ToggleCards() // Shows or hides cards
    {
        AreCardsVisible = !AreCardsVisible;
    }
}
