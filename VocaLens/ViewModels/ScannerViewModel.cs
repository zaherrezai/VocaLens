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
        EditSelectionCommand = new RelayCommand(EditSelection);
        SaveSelectionEditCommand = new RelayCommand(SaveSelectionEdit);
        CancelSelectionEditCommand = new RelayCommand(CancelSelectionEdit);
        ToggleCardsCommand = new RelayCommand(ToggleCards);
        CancelGeminiCommand = new RelayCommand(CancelGemini);
        // Remember which image each basket item came from, so its card lands in that image's folder.
        SelectionBasket.CollectionChanged += (_, change) =>
        {
            foreach (var item in change.NewItems?.OfType<SelectionItem>() ?? [])
                if (item.SourceWords.Count > 0) item.Scan ??= currentScan;
        };
        RestoreLibrary();
        RemoveEmptyAutomaticFolders();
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
    public ICommand EditSelectionCommand { get; }
    public ICommand SaveSelectionEditCommand { get; }
    public ICommand CancelSelectionEditCommand { get; }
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
    private ScanSource? currentScan;
    internal string? CurrentScanFolder => currentScan?.Folder;
    private const string AutoFoldersKey = "library.autofolders";

    private IEnumerable<ScanSource> ScanSources() =>
        SelectionBasket.Select(item => item.Scan).Append(currentScan).OfType<ScanSource>().Distinct();

    // Creates the folder of a scanned image the first time one of its cards is saved.
    private string? EnsureScanFolder(ScanSource? scan)
    {
        if (scan == null) return null;
        if (scan.Folder != null) return scan.Folder;
        string name = scan.Title;
        int suffix = 2;
        while (!AddFolder(name)) name = $"{scan.Title} ({suffix++})";
        var automatic = JsonSerializer.Deserialize<List<string>>(Preferences.Default.Get(AutoFoldersKey, "[]")) ?? [];
        automatic.Add(name);
        Preferences.Default.Set(AutoFoldersKey, JsonSerializer.Serialize(automatic));
        return scan.Folder = name;
    }

    /// <summary>
    /// Removes folders the app created by itself that hold no cards. Folders the user made are never touched:
    /// only names recorded as automatic, plus older numbered copies such as "Title (3)" of an existing folder.
    /// </summary>
    internal int RemoveEmptyAutomaticFolders()
    {
        var used = Library.SelectMany(card => card.ScanFolders.Concat(card.Categories))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var automatic = (JsonSerializer.Deserialize<List<string>>(Preferences.Default.Get(AutoFoldersKey, "[]")) ?? [])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var known = FolderNames.Concat(used).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pending = ScanSources().Select(scan => scan.Folder).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var empty = FolderNames.Where(name => !used.Contains(name) && !pending.Contains(name) &&
            (automatic.Contains(name) || (Regex.Match(name, @"^(.+) \((\d+)\)$") is { Success: true } copy &&
                known.Contains(copy.Groups[1].Value)))).ToArray();
        automatic.RemoveWhere(name => !FolderNames.Contains(name, StringComparer.OrdinalIgnoreCase) || empty.Contains(name));
        Preferences.Default.Set(AutoFoldersKey, JsonSerializer.Serialize(automatic));
        if (empty.Length == 0) return 0;
        // Keep the removed names, so a folder can be brought back if this ever guesses wrong.
        var removed = JsonSerializer.Deserialize<List<string>>(Preferences.Default.Get("library.autofolders.removed", "[]")) ?? [];
        Preferences.Default.Set("library.autofolders.removed", JsonSerializer.Serialize(removed.Concat(empty).TakeLast(200)));
        FolderNames.RemoveAll(empty.Contains);
        Preferences.Default.Set("library.folders", JsonSerializer.Serialize(FolderNames));
        return empty.Length;
    }
    internal List<string> FolderNames { get; } = JsonSerializer.Deserialize<List<string>>(Preferences.Default.Get("library.folders", "[]")) ?? [];

    internal void ForgetFolder(string name) // Saves folder removal
    {
        SaveLibrary();
        FolderNames.RemoveAll(folder => folder.Equals(name, StringComparison.OrdinalIgnoreCase));
        foreach (var scan in ScanSources().Where(scan => string.Equals(scan.Folder, name, StringComparison.OrdinalIgnoreCase)))
            scan.Folder = null;
        Preferences.Default.Set("library.folders", JsonSerializer.Serialize(FolderNames));
    }

    internal void ForgetFolders(IEnumerable<string> names)
    {
        var removed = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        FolderNames.RemoveAll(removed.Contains);
        foreach (var scan in ScanSources().Where(scan => scan.Folder != null && removed.Contains(scan.Folder)))
            scan.Folder = null;
        Preferences.Default.Set("library.folders", JsonSerializer.Serialize(FolderNames));
        SaveLibrary();
    }

    /// <summary>
    /// The protected system folder that shows every card. It is only a view of the library: cards are never
    /// copied into it and it is not stored as a folder name, so it cannot be renamed, deleted or duplicated.
    /// </summary>
    internal const string AllCardsFolder = "All Cards";

    internal static bool IsReservedFolderName(string name) =>
        name.Equals("Earlier cards", StringComparison.OrdinalIgnoreCase) ||
        name.Equals(AllCardsFolder, StringComparison.OrdinalIgnoreCase) ||
        name.Equals(UiLanguage.Get("All cards"), StringComparison.CurrentCultureIgnoreCase);

    internal bool AddFolder(string name) // Saves an empty or populated folder
    {
        if (IsReservedFolderName(name) && !name.Equals("Earlier cards", StringComparison.OrdinalIgnoreCase)) return false;
        if (FolderNames.Contains(name, StringComparer.OrdinalIgnoreCase)) return false;
        FolderNames.Add(name);
        Preferences.Default.Set("library.folders", JsonSerializer.Serialize(FolderNames));
        return true;
    }

    internal bool RenameFolder(string current, string replacement)
    {
        if (IsReservedFolderName(replacement) || IsReservedFolderName(current)) return false;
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
        foreach (var scan in ScanSources().Where(scan => string.Equals(scan.Folder, current, StringComparison.OrdinalIgnoreCase)))
            scan.Folder = replacement;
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

    internal void SaveLibrary() // Saves in the background, a moment after the last change
    {
        if (libraryReadable)
            CardLibrary.SaveSoon(Library, () => ProviderStatus = "Could not save cards on this device.");
    }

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
    public bool CanDeselectAllWords => HasScan && !IsEnriching && (CurrentImageItems().Any() ||
        Words.Any(word => word.IsWordSelected || word.IsPhraseSelected));

    private IEnumerable<SelectionItem> CurrentImageItems()
    {
        var current = Words.ToHashSet();
        return SelectionBasket.Where(item => item.SourceWords.Any(current.Contains));
    }

    // Marks the words of the open image that are in the basket, including the same word collected from another image.
    private void RefreshBasketMarks()
    {
        var keys = WordBasketKeys();
        var wordSources = SelectionBasket.Where(item => item.CardType == CardType.Word)
            .SelectMany(item => item.SourceWords).ToHashSet();
        var phraseSources = SelectionBasket.Where(item => item.Phrase != null)
            .SelectMany(item => item.Phrase!.Words).ToHashSet();
        foreach (var word in Words)
        {
            word.IsInWordBasket = wordSources.Contains(word) || keys.Contains(CardIdentity.Normalize(word.Text));
            word.IsInPhraseBasket = phraseSources.Contains(word);
        }
    }

    // A basket item leaves by itself once its card is saved with a translation; pending and failed ones stay for a retry.
    private void RemoveSavedFromBasket()
    {
        var done = SelectionBasket.Where(item => item.Draft is { } card && Library.Contains(card) &&
            !string.IsNullOrWhiteSpace(card.Translation)).ToArray();
        if (done.Length == 0) return;
        foreach (var item in done) SelectionBasket.Remove(item);
        RefreshBasketMarks();
        RefreshSelectionState();
    }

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
        return Words.Where(word => !word.IsWordSelected && !word.IsInWordBasket &&
            !existing.Contains(CardIdentity.Normalize(word.Text)));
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

        // Only this image is cleared; words and phrases collected from other images stay in the basket.
        foreach (var item in CurrentImageItems().ToArray())
        {
            SelectionBasket.Remove(item);
            if (item.Draft is { } draft && SelectionBasket.All(entry => entry.Draft != draft)) CardDrafts.Remove(draft);
        }

        foreach (var word in Words)
        {
            word.IsWordSelected = false;
            word.IsPhraseSelected = false;
        }
        RefreshBasketMarks();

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
        currentScan = new ScanSource(name);
        LoadWords(string.Empty);
        ScanWidth = scan.Width;
        ScanHeight = scan.Height;
        foreach (var word in scan.Words)
        {
            word.IsPhraseMode = IsPhraseMode;
            Words.Add(word);
        }
        RefreshBasketMarks();
        ExtractedText = scan.Text;
        SelectedImage = ImageSource.FromStream(() => new MemoryStream(scan.Pixels, false));
        OnPropertyChanged(nameof(HasScan));
        RefreshSelectionState();
        if (string.Equals(language.Code, "de", StringComparison.OrdinalIgnoreCase))
        {
            // Render the recognized image before optional dictionary work. Keep automatic
            // matching bounded so a full-page photo cannot freeze or terminate the app.
            await Task.Yield();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            await DetectAutomaticExpressionsAsync(language.Code, timeout.Token);
        }
    }

    public int ScanWidth { get; private set; }
    public int ScanHeight { get; private set; }
    public bool HasScan => ScanWidth > 0;

    internal void LoadWords(string text) // Creates words in text order
    {
        Words.Clear(); // The basket is kept: it can collect words and phrases from several images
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
            // A word already in the basket can still become part of a phrase, and the other way round.
            if (word.IsSelected == selected || (!_isPhraseMode && word.IsInWordBasket)) continue;
            if (_isPhraseMode) word.IsPhraseSelected = selected;
            else word.IsWordSelected = selected;
            changed = true;
        }
        if (changed) RefreshSelectionState();
    }

    private async void AddSelection() // Adds the current choice
    {
        if (IsEnriching) return;
        if (_isPhraseMode)
        {
            AddPhrase();
        }
        else
        {
            await AddWordsAsync();
        }
        RefreshSelectionState();
    }

    private async Task AddWordsAsync() // Adds words and rejoins OCR fragments when the dictionary confirms the compound
    {
        var existing = WordBasketKeys();
        WordToken[] selected = Words.Where(word => word.IsWordSelected).OrderBy(word => word.Index).ToArray();
        var pair = TranslationLanguages.Current;
        var merged = new Dictionary<WordToken, (string Text, WordToken[] Sources)>();
        var consumed = new HashSet<WordToken>();

        // A separable verb can place its particle at the end of a clause, far from its conjugated verb.
        foreach (WordToken particle in selected.Where(word => SeparableParticles.Contains(word.Text,
                     StringComparer.OrdinalIgnoreCase) && IsClauseFinalParticle(word)))
        {
            foreach (WordToken verb in selected.Where(word => word.Index < particle.Index && !consumed.Contains(word))
                         .OrderByDescending(word => word.Index))
            {
                if (!AreInSameClause(verb, particle)) continue;
                string candidate = particle.Text + verb.Text;
                string? dictionaryHeadword = await FindDictionaryHeadwordAsync(candidate,
                    pair.SourceLanguage, pair.TargetLanguage);
                if (dictionaryHeadword == null) continue;
                merged[particle] = (dictionaryHeadword, [verb, particle]);
                consumed.Add(verb);
                consumed.Add(particle);
                break;
            }
        }

        for (int i = 0; i < selected.Length; i++)
        {
            WordToken word = selected[i];
            if (merged.TryGetValue(word, out var separatedVerb))
            {
                if (existing.Add(CardIdentity.Normalize(separatedVerb.Text)))
                    SelectionBasket.Add(SelectionItem.FromJoinedWords(separatedVerb.Sources, separatedVerb.Text));
                continue;
            }
            if (consumed.Contains(word)) continue;
            if (i + 1 < selected.Length && selected[i + 1].Index == word.Index + 1 &&
                !consumed.Contains(selected[i + 1]))
            {
                WordToken next = selected[i + 1];
                string joined = string.Concat(word.Text, next.Text);
                ProviderStatus = $"{UiLanguage.Get("Checking dictionary")}: {joined}";
                string? headword = await FindDictionaryHeadwordAsync(joined, pair.SourceLanguage, pair.TargetLanguage);
                if (headword != null)
                {
                    if (existing.Add(CardIdentity.Normalize(headword)))
                        SelectionBasket.Add(SelectionItem.FromJoinedWords(new[] { word, next }, headword));
                    word.IsWordSelected = false;
                    next.IsWordSelected = false;
                    i++;
                    continue;
                }
            }
            if (existing.Add(CardIdentity.Normalize(word.Text)))
                SelectionBasket.Add(SelectionItem.FromWord(word));
            word.IsWordSelected = false;
        }
        foreach (WordToken word in selected) word.IsWordSelected = false;
        RefreshBasketMarks();
        ProviderStatus = SelectionBasket.Count > 0
            ? $"{UiLanguage.Get("Added to selection")}: {string.Join(", ", selected.Select(word => word.Text))}"
            : UiLanguage.Get("Select at least one word");
    }

    private static readonly string[] SeparableParticles =
        ["ab", "an", "auf", "aus", "bei", "ein", "fest", "her", "hin", "los", "mit", "nach", "nieder", "vor", "weg", "weiter", "wieder", "zu", "zurück", "zusammen", "durch", "über", "um", "unter", "voll", "vorbei", "vorüber", "weg", "wieder"];

    private bool IsClauseFinalParticle(WordToken particle)
    {
        int end = Math.Min(ExtractedText.Length, particle.Start + particle.Length);
        if (end >= ExtractedText.Length) return true;
        string after = ExtractedText[end..];
        int boundary = after.IndexOfAny(['.', '!', '?', ';', ':', '\n']);
        string clauseTail = boundary >= 0 ? after[..boundary] : after;
        return !Regex.IsMatch(clauseTail, @"\p{L}");
    }

    private bool AreInSameClause(WordToken first, WordToken second)
    {
        int start = Math.Min(first.Start + first.Length, second.Start + second.Length);
        int end = Math.Max(first.Start, second.Start);
        if (start >= end || start >= ExtractedText.Length) return true;
        string between = ExtractedText[start..Math.Min(end, ExtractedText.Length)];
        return !between.Any(character => character is '.' or '!' or '?' or ';' or ':' or '\n');
    }

    private static async Task<string?> FindDictionaryHeadwordAsync(string candidate, string sourceLanguage,
        string targetLanguage)
    {
        string normalized = JsonlDictionaryImporter.Normalize(candidate);
        foreach (string target in new[] { targetLanguage, "und" }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var matches = await SqliteDictionaryService.Default.LookupAsync(
                new DictionaryQuery(candidate, sourceLanguage, target, 8));
            var exact = matches.FirstOrDefault(entry =>
                string.Equals(JsonlDictionaryImporter.Normalize(entry.Headword), normalized, StringComparison.Ordinal) ||
                string.Equals(JsonlDictionaryImporter.Normalize(entry.Lemma ?? string.Empty), normalized, StringComparison.Ordinal) ||
                entry.Forms?.Any(form => string.Equals(JsonlDictionaryImporter.Normalize(form.Text), normalized,
                    StringComparison.Ordinal)) == true);
            if (exact != null) return exact.Headword;
        }
        return null;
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
        RefreshBasketMarks();
        RefreshSelectionState();
    }

    private void EditSelection(object? value)
    {
        if (!IsEnriching && value is SelectionItem item) item.BeginEdit();
    }

    private async void SaveSelectionEdit(object? value)
    {
        if (IsEnriching || value is not SelectionItem item) return;
        if (!item.CommitEdit())
        {
            ProviderStatus = UiLanguage.Get("Enter a word or phrase before saving");
            return;
        }
        ProviderStatus = $"{UiLanguage.Get("Updated selection")}: {item.Text}";
        if (item.Draft is not { } card ||
            (string.Equals(card.CardTitle, item.Text, StringComparison.Ordinal) && card.CardType == item.CardType)) return;

        card.PrepareForTitleRetry(item.Text, item.CardType);
        card.GenerationStatus = $"{UiLanguage.Get("Checking dictionary")}: {card.CardTitle}";
        ProviderStatus = card.GenerationStatus;
        if (!TrySaveLibrary())
        {
            ProviderStatus = UiLanguage.Get("Could not save cards on this device.");
            return;
        }
        await CompleteSavedCardAsync(card);
    }

    private void CancelSelectionEdit(object? value)
    {
        if (!IsEnriching && value is SelectionItem item) item.CancelEdit();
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
            PrepareCardDrafts(pair, items, fromScan);
            var batch = CardDrafts.ToArray();
            if (batch.Length > 0)
            {
                // Only the local dictionary is checked before the cards open; AI fills the rest in the background.
                await CheckDictionaryAsync(batch, pair, cancellation.Token);
                QueueForAi(batch.Where(card => card.NeedsEnrichment), fromScan ? ExtractedText : "");
            }
            else
                ProviderStatus = UiLanguage.Get("Selected cards already have translations");
            var missingDictionary = items.Select(item => item.Draft).OfType<CardDraft>()
                .Where(card => card.DictionaryEntryMissing).Select(card => card.DisplayText)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (missingDictionary.Length > 0)
            {
                string message = $"{UiLanguage.Get("Words not found in Kaikki")} · {string.Join(", ", missingDictionary)}";
                ProviderStatus = batch.Length > 0 ? $"{ProviderStatus} · {message}" : message;
            }

            foreach (var item in items) item.CreatedHere = false;
            if (fromScan) RemoveSavedFromBasket();
        }
        catch (OperationCanceledException)
        {
            ProviderStatus = UiLanguage.Get("Request cancelled");
            foreach (var card in items.Select(item => item.Draft).OfType<CardDraft>().Where(card => card.NeedsEnrichment))
                card.GenerationStatus = $"{UiLanguage.Get("Request cancelled")} · {card.CardTitle}";
        }
        catch (Exception ex)
        {
            _ = AppDiagnostics.RecordAsync(DiagnosticEvent.CardCompletionFailed);
            System.Diagnostics.Debug.WriteLine(ex);
            ProviderStatus = UiLanguage.Get("Could not check the offline dictionary.");
            foreach (var card in items.Select(item => item.Draft).OfType<CardDraft>().Where(card => card.NeedsEnrichment))
                card.GenerationStatus = $"{ProviderStatus} · {card.CardTitle}";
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
        int itemNumber = 0;
        foreach (var item in items)
        {
            itemNumber++;
            ProviderStatus = $"{UiLanguage.Get("Preparing card")} · {item.Text} ({itemNumber}/{items.Length})";
            var matches = Library.Where(existing => CardIdentity.Matches(existing, item.CardType,
                pair.SourceLanguage, pair.TargetLanguage, item.Text)).ToArray();
            bool isNew = matches.Length == 0;
            var card = isNew
                ? new CardDraft(item.CardType, item.Text, item.SourceWords.Select(word => word.Index).ToArray())
                    { SourceLanguage = pair.SourceLanguage, TranslationLanguage = pair.TargetLanguage }
                : CardIdentity.Best(matches);
            if (isNew)
            {
                Library.Add(card);
                item.CreatedHere = true;
            }
            if (fromScan && EnsureScanFolder(item.Scan ?? currentScan) is { } folder && !card.ScanFolders.Contains(folder))
                card.ScanFolders.Add(folder);
            item.Draft = card;
            if (card.NeedsEnrichment)
            {
                if (!CardDrafts.Contains(card)) CardDrafts.Add(card);
            }
        }
    }

    private async Task CompleteCardsAsync(CardDraft[] batch, LanguagePair pair, string context, CancellationToken token)
    {
        await CheckDictionaryAsync(batch, pair, token);
        await CompleteWithAiAsync(batch, pair, context, token);
    }

    private async Task CheckDictionaryAsync(CardDraft[] batch, LanguagePair pair, CancellationToken token)
    {
        int cardNumber = 0;
        foreach (var card in batch)
        {
            token.ThrowIfCancellationRequested();
            cardNumber++;
            card.GenerationStatus = $"{UiLanguage.Get("Checking dictionary")} · {card.CardTitle} ({cardNumber}/{batch.Length})";
            ProviderStatus = card.GenerationStatus;
            bool found = false;
            try { found = await DictionaryCardEnrichment.Default.FillAsync(card, token); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
            if (pair.SourceLanguage == "de" && card.CardType == CardType.Word)
            {
                card.DictionaryEntryMissing = !found;
                if (!found)
                {
                    card.GenerationStatus = $"{UiLanguage.Get("Not found in dictionary; sending to AI")} · {card.CardTitle}";
                    ProviderStatus = card.GenerationStatus;
                }
                else
                {
                    card.GenerationStatus = $"{UiLanguage.Get("Dictionary entry found")} · {card.CardTitle}";
                }
            }
            else if (!found && card.CardType == CardType.Phrase)
            {
                card.GenerationStatus = $"{UiLanguage.Get("Not found in dictionary; sending to AI")} · {card.CardTitle}";
            }
        }
    }

    private async Task CompleteWithAiAsync(CardDraft[] batch, LanguagePair pair, string context, CancellationToken token)
    {
        int cardNumber;
        var translator = OfflineTranslation.ForCards(pair);
        bool useOllama = translator?.Id == "ollama" && translator.Supports(pair);
        var onlineCards = batch.Where(card => !useOllama && (card.NeedsOnlineFields || card.DictionaryEntryMissing)).ToArray();
        string? onlineFailure = null;
        for (int i = 0; i < onlineCards.Length; i++)
        {
            var card = onlineCards[i];
            card.GenerationStatus = $"{UiLanguage.Get("AI is processing")} · {card.CardTitle} ({i + 1}/{onlineCards.Length})";
            ProviderStatus = card.GenerationStatus;
            string? failure = await TryEnrichOnlineAsync([card], pair.SourceLanguage, pair.TargetLanguage, context, token);
            if (failure != null)
            {
                onlineFailure ??= failure;
                card.GenerationStatus = $"{UiLanguage.Get("AI could not complete this card")} · {card.CardTitle}";
            }
            else if (!card.NeedsEnrichment)
            {
                card.GenerationStatus = $"{UiLanguage.Get("AI finished")} · {card.CardTitle} ({i + 1}/{onlineCards.Length})";
            }
            else if (card.DictionaryEntryMissing && !card.NeedsOnlineFields)
            {
                card.GenerationStatus = $"{UiLanguage.Get("AI finished")} · {card.CardTitle} · {UiLanguage.Get("Not found in dictionary")}";
            }
            else
            {
                card.GenerationStatus = $"{UiLanguage.Get("Card is incomplete; edit or retry")} · {card.CardTitle}";
            }
            ProviderStatus = card.GenerationStatus;
        }
        if (useOllama && !await translator!.IsAvailableAsync(pair, token))
        {
            ProviderStatus = UiLanguage.Get("The selected Ollama model is unavailable.");
            foreach (var card in batch)
                card.GenerationStatus = $"{ProviderStatus} · {card.CardTitle}";
            return;
        }
        cardNumber = 0;
        foreach (var card in batch)
        {
            token.ThrowIfCancellationRequested();
            cardNumber++;
            if (useOllama)
            {
                card.GenerationStatus = $"{UiLanguage.Get("AI is processing")} · {card.CardTitle} ({cardNumber}/{batch.Length})";
                ProviderStatus = card.GenerationStatus;
            }
            await TryTranslateWithModelAsync(card, pair, translator, token);
            await FillLocalCardDetailsAsync(card, pair, context, translator, token);
            await DictionaryCardEnrichment.TranslateFieldsAsync(card, translator, token);
            if (!card.NeedsEnrichment && (string.IsNullOrWhiteSpace(card.GenerationStatus) || useOllama))
                card.GenerationStatus = $"{UiLanguage.Get("Card is complete")} · {card.CardTitle}" +
                    (card.DictionaryEntryMissing ? $" · {UiLanguage.Get("Not found in dictionary")}" : "");
            else if (card.DictionaryEntryMissing && !card.NeedsOnlineFields && useOllama)
                card.GenerationStatus = $"{UiLanguage.Get("AI finished")} · {card.CardTitle} · {UiLanguage.Get("Not found in dictionary")}";
            else if (card.NeedsEnrichment && !onlineCards.Contains(card))
                card.GenerationStatus = $"{UiLanguage.Get("Card is incomplete; edit or retry")} · {card.CardTitle}";
            if (useOllama || !onlineCards.Contains(card)) ProviderStatus = card.GenerationStatus ?? "";
        }

        int translated = batch.Count(card => !string.IsNullOrWhiteSpace(card.Translation));
        int translationOnly = batch.Count(card => !string.IsNullOrWhiteSpace(card.Translation) && !card.HasLearningDetails);
        int complete = batch.Count(card => !card.NeedsOnlineFields);
        ProviderStatus = onlineFailure == null && onlineCards.Length > 0
            ? $"{UiLanguage.Get("Cards completed online")} · {complete}/{batch.Length}"
            : $"{UiLanguage.Get("Card generation finished")} · {complete}/{batch.Length}";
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
