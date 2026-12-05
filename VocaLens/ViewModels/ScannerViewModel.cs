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
        SelectAllWordsCommand = new RelayCommand(SelectAllWords);
        DeselectAllWordsCommand = new RelayCommand(DeselectAllWords);
        ToggleTokenCommand = new RelayCommand(ToggleToken);
        AddSelectionCommand = new RelayCommand(AddSelection);
        RemoveSelectionCommand = new RelayCommand(RemoveSelection);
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
    public ICommand SelectAllWordsCommand { get; }
    public ICommand DeselectAllWordsCommand { get; }
    public ICommand ToggleTokenCommand { get; }
    public ICommand AddSelectionCommand { get; }
    public ICommand RemoveSelectionCommand { get; }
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
    internal string? CurrentScanFolder => currentScanFolder;
    internal List<string> FolderNames { get; } = JsonSerializer.Deserialize<List<string>>(Preferences.Default.Get("library.folders", "[]")) ?? [];

    internal void ForgetFolder(string name) // Saves folder removal
    {
        SaveLibrary();
        FolderNames.RemoveAll(folder => folder.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (string.Equals(currentScanFolder, name, StringComparison.OrdinalIgnoreCase)) currentScanFolder = null;
        Preferences.Default.Set("library.folders", JsonSerializer.Serialize(FolderNames));
    }

    internal void ForgetFolders(IEnumerable<string> names)
    {
        var removed = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        FolderNames.RemoveAll(removed.Contains);
        if (currentScanFolder != null && removed.Contains(currentScanFolder)) currentScanFolder = null;
        Preferences.Default.Set("library.folders", JsonSerializer.Serialize(FolderNames));
        SaveLibrary();
    }

    internal bool AddFolder(string name) // Saves an empty or populated folder
    {
        if (FolderNames.Contains(name, StringComparer.OrdinalIgnoreCase)) return false;
        FolderNames.Add(name);
        Preferences.Default.Set("library.folders", JsonSerializer.Serialize(FolderNames));
        return true;
    }

    internal bool RenameFolder(string current, string replacement)
    {
        if (replacement.Equals("Earlier cards", StringComparison.OrdinalIgnoreCase)) return false;
        var known = FolderNames.Concat(Library.SelectMany(card => card.ScanFolders.Concat(card.Categories)));
        if (!current.Equals(replacement, StringComparison.OrdinalIgnoreCase) &&
            known.Contains(replacement, StringComparer.OrdinalIgnoreCase)) return false;

        int folderIndex = FolderNames.FindIndex(name => name.Equals(current, StringComparison.OrdinalIgnoreCase));
        if (folderIndex >= 0) FolderNames[folderIndex] = replacement;
        foreach (var card in Library)
        {
            ReplaceFolderName(card.ScanFolders, current, replacement);
            ReplaceFolderName(card.Categories, current, replacement);
        }
        if (string.Equals(currentScanFolder, current, StringComparison.OrdinalIgnoreCase))
            currentScanFolder = replacement;
        Preferences.Default.Set("library.folders", JsonSerializer.Serialize(FolderNames));
        SaveLibrary();
        return true;
    }

    private static void ReplaceFolderName(List<string> folders, string current, string replacement)
    {
        for (int i = 0; i < folders.Count; i++)
            if (folders[i].Equals(current, StringComparison.OrdinalIgnoreCase))
                folders[i] = replacement;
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

    internal bool TrySaveDifficulty(CardDraft card, int rating)
    {
        int? previousRating = card.DifficultyRating;
        int? previousDifficulty = card.Difficulty;
        card.DifficultyRating = rating == 0 ? null : rating;
        card.Difficulty = null;
        if (TrySaveLibrary()) return true;
        card.DifficultyRating = previousRating;
        card.Difficulty = previousDifficulty;
        return false;
    }

    internal void SaveLibrary() => TrySaveLibrary();

    internal bool TrySaveLibrary()
    {
        if (!libraryReadable) return false;
        try
        {
            CardLibrary.Save(Library);
            return true;
        }
        catch (Exception)
        {
            ProviderStatus = "Could not save cards on this device.";
            return false;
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
            OnPropertyChanged(nameof(CanAddSelection));
            OnPropertyChanged(nameof(CanSelectAllWords));
            OnPropertyChanged(nameof(CanDeselectAllWords));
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
    public string SelectionAddState =>
        (_isPhraseMode ? Words.Count(word => word.IsPhraseSelected) >= 2 : Words.Any(word => word.IsWordSelected))
            ? "Pending" : SelectionBasket.Count > 0 ? "Added" : "Empty";
    public bool CanAddSelection => !IsEnriching && SelectionAddState == "Pending";
    public bool ShowSelectAllWords => IsWordMode && HasScan && Words.Count > 0;
    public bool CanSelectAllWords => ShowSelectAllWords && !IsEnriching && UnselectedWords().Any();
    public bool CanDeselectAllWords => HasScan && !IsEnriching && (SelectionBasket.Count > 0 ||
        Words.Any(word => word.IsWordSelected || word.IsPhraseSelected));

    private void RefreshSelectionState()
    {
        OnPropertyChanged(nameof(SelectionAddState));
        OnPropertyChanged(nameof(CanAddSelection));
        OnPropertyChanged(nameof(ShowSelectAllWords));
        OnPropertyChanged(nameof(CanSelectAllWords));
        OnPropertyChanged(nameof(CanDeselectAllWords));
    }

    private HashSet<string> WordBasketKeys() =>
        SelectionBasket.Where(item => item.CardType == CardType.Word)
            .Select(item => CardIdentity.Normalize(item.Text)).ToHashSet(StringComparer.Ordinal);

    private IEnumerable<WordToken> UnselectedWords()
    {
        var existing = WordBasketKeys();
        return Words.Where(word => !word.IsWordSelected && !existing.Contains(CardIdentity.Normalize(word.Text)));
    }

    private void SelectAllWords()
    {
        if (!ShowSelectAllWords || IsEnriching) return;
        foreach (var word in UnselectedWords())
            word.IsWordSelected = true;
        RefreshSelectionState();
    }

    private void DeselectAllWords()
    {
        if (!CanDeselectAllWords) return;

        foreach (var draft in SelectionBasket.Select(item => item.Draft).OfType<CardDraft>().Distinct())
            CardDrafts.Remove(draft);
        SelectionBasket.Clear();

        foreach (var word in Words)
        {
            word.IsWordSelected = false;
            word.IsPhraseSelected = false;
            word.IsInWordBasket = false;
            word.IsInPhraseBasket = false;
        }

        OnPropertyChanged(nameof(CardsJson));
        RefreshSelectionState();
    }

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
                await ScanStream(image, source);
            }
#else
            var file = await FilePicker.Default.PickAsync(new PickOptions { FileTypes = FilePickerFileType.Images });
            if (file != null) await ScanImage(file);
#endif
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            _ = AppDiagnostics.RecordAsync(DiagnosticEvent.ImageRecognitionFailed);
            ProviderStatus = "Could not read this image. Try a JPEG or PNG.";
        }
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
        await ScanStream(stream, source);
    }

    private async Task ScanStream(Stream stream, ScanLanguage language) // Loads the recognized words
    {
        if (!ScanLanguages.Available(language))
        {
            var page = Application.Current?.Windows.FirstOrDefault()?.Page;
            if (page == null || !await page.DisplayAlertAsync(language.Name, UiLanguage.Get("Download OCR package"),
                UiLanguage.Get("Download"), UiLanguage.Get("Cancel"))) return;
            ProviderStatus = UiLanguage.Get("Preparing language…");
            try { await ScanLanguages.PrepareAsync(language, download: true); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _ = AppDiagnostics.RecordAsync(DiagnosticEvent.OcrDownloadFailed);
                System.Diagnostics.Debug.WriteLine(ex);
                ProviderStatus = UiLanguage.Get("Language download failed. Try again.");
                return;
            }
        }
        var scan = await ImageScanner.ReadAsync(stream, language);
        _ = AppDiagnostics.RecordAsync(DiagnosticEvent.ImageRecognitionCompleted);
        var firstWord = scan.Words.FirstOrDefault();
        string title = firstWord == null ? "" : string.Join(" ", scan.Words.TakeWhile(word =>
            Math.Abs(word.Bounds.Center.Y - firstWord.Bounds.Center.Y) <= Math.Max(1, firstWord.Bounds.Height / 2))
            .Take(6).Select(word => word.Text));
        string name = string.IsNullOrWhiteSpace(title)
            ? $"{UiLanguage.Get("Image scan")} · {DateTime.Now:d}"
            : title.Length > 60 ? title[..60].TrimEnd() : title;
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
        RefreshSelectionState();
    }

    public int ScanWidth { get; private set; }
    public int ScanHeight { get; private set; }
    public bool HasScan => ScanWidth > 0;

    internal void LoadWords(string text) // Creates words in text order
    {
        Words.Clear();
        SelectionBasket.Clear();
        RefreshSelectionState();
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
        RefreshSelectionState();

        foreach (WordToken word in Words)
        {
            word.IsPhraseMode = phraseMode;
        }
    }

    private void ToggleToken(object? value) // Toggles the current choice
    {
        if (value is not WordToken word) return;
        SetTokenSelection(new[] { word }, !word.IsSelected);
    }

    internal void SetTokenSelection(IEnumerable<WordToken> words, bool selected)
    {
        if (IsEnriching) return;
        bool changed = false;
        foreach (var word in words)
        {
            if (word.IsSelected == selected || (!_isPhraseMode && word.IsInWordBasket)) continue;
            if (_isPhraseMode) word.IsPhraseSelected = selected;
            else word.IsWordSelected = selected;
            changed = true;
        }
        if (changed) RefreshSelectionState();
    }

    private void AddSelection() // Adds the current choice
    {
        if (IsEnriching) return;
        if (_isPhraseMode)
        {
            AddPhrase();
        }
        else
        {
            AddWords();
        }
        RefreshSelectionState();
    }

    private void AddWords() // Adds separate words
    {
        var existing = WordBasketKeys();
        foreach (WordToken word in Words.Where(word => word.IsWordSelected).OrderBy(word => word.Index))
        {
            if (existing.Add(CardIdentity.Normalize(word.Text)))
                SelectionBasket.Add(SelectionItem.FromWord(word));
            word.IsWordSelected = false;
        }
        foreach (var word in Words)
            word.IsInWordBasket = existing.Contains(CardIdentity.Normalize(word.Text));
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
            string key = CardIdentity.Normalize(item.Word.Text);
            foreach (var word in Words.Where(word => CardIdentity.Normalize(word.Text) == key))
                word.IsInWordBasket = false;
        }

        if (item.Phrase != null)
        {
            foreach (WordToken word in item.Phrase.Words)
            {
                word.IsInPhraseBasket = SelectionBasket.Any(entry => entry.Phrase?.Words.Contains(word) == true);
            }
        }
        RefreshSelectionState();
    }

    internal async Task<CardDraft[]> CreateSelectionCardsAsync()
    {
        if (IsEnriching) return [];
        var items = SelectionBasket.ToArray();
        await CreateCardsAsync(items, fromScan: true);
        return items.Select(item => item.Draft).OfType<CardDraft>().DistinctBy(card => card.Id).ToArray();
    }

    internal async Task<CardDraft?> CreateTextCardAsync(string text)
    {
        var item = SelectionItem.FromText(text);
        await CreateCardsAsync([item], fromScan: false);
        return item.Draft;
    }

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
            var rejected = await PrepareCardDraftsAsync(pair, items, fromScan, cancellation.Token);
            var batch = CardDrafts.ToArray();
            if (batch.Length > 0)
                await CompleteCardsAsync(batch, pair, fromScan ? ExtractedText : "", cancellation.Token);
            else if (rejected.Count == 0)
                ProviderStatus = UiLanguage.Get("Selected cards already have translations");
            if (rejected.Count > 0)
            {
                string message = $"{UiLanguage.Get("Words not found in Kaikki")} · {string.Join(", ", rejected)}";
                ProviderStatus = items.Any(item => item.Draft != null) ? $"{ProviderStatus} · {message}" : message;
            }

            foreach (var item in items) item.CreatedHere = false;
        }
        catch (OperationCanceledException)
        {
            ProviderStatus = UiLanguage.Get("Request cancelled");
        }
        catch (Exception ex)
        {
            _ = AppDiagnostics.RecordAsync(DiagnosticEvent.CardCompletionFailed);
            System.Diagnostics.Debug.WriteLine(ex);
            ProviderStatus = UiLanguage.Get("Could not check the offline dictionary.");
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

    private async Task<List<string>> PrepareCardDraftsAsync(LanguagePair pair, SelectionItem[] items, bool fromScan,
        CancellationToken token)
    {
        CardDrafts.Clear();
        var rejected = new List<string>();
        foreach (var item in items)
        {
            token.ThrowIfCancellationRequested();
            var matches = Library.Where(existing => CardIdentity.Matches(existing, item.CardType,
                pair.SourceLanguage, pair.TargetLanguage, item.Text)).ToArray();
            bool isNew = matches.Length == 0;
            var card = isNew
                ? new CardDraft(item.CardType, item.Text, item.Word != null ? [item.Word.Index]
                    : item.Phrase?.Words.Select(word => word.Index).ToArray() ?? [])
                    { SourceLanguage = pair.SourceLanguage, TranslationLanguage = pair.TargetLanguage }
                : CardIdentity.Best(matches);
            if (pair.SourceLanguage == "de" && item.CardType == CardType.Word && !card.HasDictionaryRelations &&
                !await DictionaryCardEnrichment.Default.FillAsync(card, token))
            {
                item.Draft = null;
                rejected.Add(item.Text);
                continue;
            }
            if (isNew)
            {
                Library.Add(card);
                item.CreatedHere = true;
            }
            if (fromScan && currentScanFolder != null && !card.ScanFolders.Contains(currentScanFolder))
                card.ScanFolders.Add(currentScanFolder);
            item.Draft = card;
            if (card.NeedsEnrichment && !CardDrafts.Contains(card)) CardDrafts.Add(card);
        }
        return rejected;
    }

    private async Task CompleteCardsAsync(CardDraft[] batch, LanguagePair pair, string context, CancellationToken token)
    {
        foreach (var card in batch)
        {
            token.ThrowIfCancellationRequested();
            try { await DictionaryCardEnrichment.Default.FillAsync(card, token); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        var translator = OfflineTranslation.ForCards(pair);
        bool useOllama = translator?.Id == "ollama" && translator.Supports(pair);
        var onlineCards = batch.Where(card => !useOllama && card.NeedsOnlineFields).ToArray();
        string? onlineFailure = onlineCards.Length == 0 ? null
            : await TryEnrichOnlineAsync(onlineCards, pair.SourceLanguage, pair.TargetLanguage, context, token);
        if (useOllama && !await translator!.IsAvailableAsync(pair, token))
        {
            ProviderStatus = UiLanguage.Get("The selected Ollama model is unavailable.");
            return;
        }
        foreach (var card in batch)
        {
            token.ThrowIfCancellationRequested();
            await TryTranslateWithModelAsync(card, pair, translator, token);
            await FillLocalCardDetailsAsync(card, pair, context, translator, token);
            await DictionaryCardEnrichment.TranslateFieldsAsync(card, translator, token);
        }

        int translated = batch.Count(card => !string.IsNullOrWhiteSpace(card.Translation));
        int translationOnly = batch.Count(card => !string.IsNullOrWhiteSpace(card.Translation) && !card.HasLearningDetails);
        ProviderStatus = onlineFailure == null && onlineCards.Length > 0
            ? $"{UiLanguage.Get("Cards completed online")} · {translated}/{batch.Length}"
            : $"{UiLanguage.Get("Translated offline")} {translated}/{batch.Length}";
        if (onlineFailure != null) ProviderStatus = $"{onlineFailure} · {ProviderStatus}";
        if (translationOnly > 0) ProviderStatus += $" · {UiLanguage.Get("Translation only")} {translationOnly}";
        if (translated < batch.Length) ProviderStatus += $" · {UiLanguage.Get("Some cards need a translation")}";
    }

    private static async Task<bool> TryTranslateWithModelAsync(CardDraft card, LanguagePair pair,
        ILocalTranslator? translator, CancellationToken cancellationToken = default)
    {
        if (translator == null || !string.IsNullOrWhiteSpace(card.Translation)) return false;
        try
        {
            if (!await translator.IsAvailableAsync(pair, cancellationToken)) return false;
            var result = await translator.TranslateAsync(new(card.CardTitle, pair), cancellationToken);
            if (string.IsNullOrWhiteSpace(result.Text)) return false;
            card.Translation = result.Text;
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return false;
        }
    }

    private void ToggleCards() // Shows or hides cards
    {
        AreCardsVisible = !AreCardsVisible;
    }
}
