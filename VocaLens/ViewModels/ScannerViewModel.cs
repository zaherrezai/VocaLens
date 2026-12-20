using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using System.Windows.Input;
using VocaLens.Services;
using VocaLens.Models;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Translation;
using VocaLens.Services.Storage;
using VocaLens.Services.Cards;
using VocaLens.Services.Packages;

namespace VocaLens.ViewModels;

/// <summary>
/// The scanner page: reads text from a photo, lets the user pick words and phrases,
/// and turns the selection into cards. Completing the cards is done by <see cref="ICardCompletionService"/>.
/// </summary>
internal partial class ScannerViewModel : BaseViewModel
{
    private string _extractedText = string.Empty;
    private ImageSource? _selectedImage;
    private bool _areCardsVisible;
    private bool _isPhraseMode;
    private ScanSource? currentScan;

    private readonly ICardLibrary cardLibrary;
    private readonly IAppStatus status;
    private readonly ICardCompletionService cardCompletion;
    private readonly ICardAiQueue aiQueue;
    private readonly IDictionaryService dictionary;
    private readonly ILanguageRegistry languages;
    private readonly ILanguagePackageStatus packageStatus;
    private readonly ITranslationLanguages translationLanguages;
    private readonly IScanLanguages scanLanguages;
    private readonly IImageScanner imageScanner;
    private readonly IAppDiagnostics diagnostics;

    public ScannerViewModel(ICardLibrary cardLibrary, IAppStatus status, ICardCompletionService cardCompletion,
        IDictionaryService dictionary, ILanguageRegistry languages, ILanguagePackageStatus packageStatus,
        ITranslationLanguages translationLanguages, IScanLanguages scanLanguages, IImageScanner imageScanner,
        IAppDiagnostics diagnostics, ICardAiQueue aiQueue)
    {
        this.aiQueue = aiQueue;
        aiQueue.CardUpdated += AiQueueCardUpdated;
        this.translationLanguages = translationLanguages;
        this.scanLanguages = scanLanguages;
        this.imageScanner = imageScanner;
        this.diagnostics = diagnostics;
        this.languages = languages;
        this.packageStatus = packageStatus;
        this.cardLibrary = cardLibrary;
        this.status = status;
        this.cardCompletion = cardCompletion;
        this.dictionary = dictionary;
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
        CancelCommand = new RelayCommand(status.CancelWork);
        status.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(IAppStatus.Message)) OnPropertyChanged(nameof(StatusMessage));
            if (change.PropertyName != nameof(IAppStatus.IsBusy)) return;
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(IsIdle));
            OnPropertyChanged(nameof(CanAddSelection));
            OnPropertyChanged(nameof(CanSelectAllWords));
            OnPropertyChanged(nameof(CanDeselectAllWords));
        };
        // Remember which image each basket item came from, so its card lands in that image's folder.
        SelectionBasket.CollectionChanged += (_, change) =>
        {
            if (change.NewItems == null) return;
            foreach (var item in change.NewItems.OfType<SelectionItem>())
            {
                if (item.SourceWords.Count > 0 && item.Scan == null) item.Scan = currentScan;
            }
        };
        if (!cardLibrary.IsReadable)
            status.Message = "Could not open the saved library. Changes will stay in this session.";
        else
            RemoveEmptyScanFolders();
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
    /// <summary>Stops the running card request.</summary>
    public ICommand CancelCommand { get; }

    /// <summary>Words recognized in the photo, in reading order.</summary>
    public ObservableCollection<WordToken> Words { get; } = new();
    /// <summary>Words and phrases the user added and wants cards for.</summary>
    public ObservableCollection<SelectionItem> SelectionBasket { get; } = new();
    /// <summary>Cards of the current request that still need information.</summary>
    public ObservableCollection<Card> CardsInProgress { get; } = new();

    /// <summary>The folder of the current image scan, if a card was already saved from it.</summary>
    internal Guid? CurrentScanFolderId =>
        currentScan?.FolderId is { } id && cardLibrary.FindFolder(id) != null ? id : null;

    /// <summary>
    /// Returns the folder of a scanned image. It is created the first time a card from the image is saved,
    /// so looking at images without making cards leaves no empty folders behind.
    /// </summary>
    private Guid? EnsureScanFolder(ScanSource? scan)
    {
        if (scan == null) return null;
        if (scan.FolderId is { } id && cardLibrary.FindFolder(id) != null) return id;
        scan.FolderId = cardLibrary.CreateUniqueFolder(CardFolder.RootId, scan.Title, FolderKind.Scan).Id;
        return scan.FolderId;
    }

    /// <summary>
    /// Removes scan folders the app created by itself that hold no cards and no subfolders
    /// (older versions created the folder as soon as an image was opened). Folders made by the user are never touched.
    /// </summary>
    private void RemoveEmptyScanFolders()
    {
        var empty = cardLibrary.Descendants(CardFolder.RootId)
            .Select(entry => entry.Folder)
            .Where(folder => folder.Kind == FolderKind.Scan && folder.CardIds.Count == 0 &&
                cardLibrary.ChildFolders(folder.Id).Count == 0)
            .Select(folder => folder.Id)
            .ToArray();
        if (empty.Length == 0) return;
        cardLibrary.DeleteFolders(empty);
        SaveLibrary();
    }

    /// <summary>True while a card request is running anywhere in the app.</summary>
    public bool IsBusy => status.IsBusy;
    /// <summary>True when no card request is running; buttons bind to this.</summary>
    public bool IsIdle => !IsBusy;
    /// <summary>The app status line.</summary>
    public string StatusMessage
    {
        get => status.Message;
        set => status.Message = value;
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
    public bool CanAddSelection => !IsBusy && SelectionAddState == "Pending";
    public bool ShowSelectAllWords => IsWordMode && HasScan && Words.Count > 0;
    public bool CanSelectAllWords => ShowSelectAllWords && !IsBusy && UnselectedWords().Any();
    public bool CanDeselectAllWords => HasScan && !IsBusy && (CurrentImageItems().Any() ||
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
        return Words.Where(word => !word.IsWordSelected && !word.IsInWordBasket &&
            !existing.Contains(CardIdentity.Normalize(word.Text)));
    }

    /// <summary>Basket items picked from the image that is open now.</summary>
    private IEnumerable<SelectionItem> CurrentImageItems()
    {
        var current = Words.ToHashSet();
        return SelectionBasket.Where(item => item.SourceWords.Any(current.Contains));
    }

    /// <summary>
    /// Marks the words of the open image that are in the basket,
    /// including the same word collected from another image.
    /// </summary>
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

    /// <summary>
    /// Removes basket items whose card is saved with a translation.
    /// Cards that are still waiting or failed stay in the basket for another try.
    /// </summary>
    private void RemoveSavedFromBasket()
    {
        var done = SelectionBasket.Where(item => item.Draft is { } card && cardLibrary.Cards.Contains(card) &&
            !string.IsNullOrWhiteSpace(card.Translation)).ToArray();
        if (done.Length == 0) return;
        foreach (var item in done) SelectionBasket.Remove(item);
        RefreshBasketMarks();
        RefreshSelectionState();
    }

    private void SelectAllWords()
    {
        if (!ShowSelectAllWords || IsBusy) return;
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
            if (item.Draft is { } draft && SelectionBasket.All(entry => entry.Draft != draft))
                CardsInProgress.Remove(draft);
        }

        foreach (var word in Words)
        {
            word.IsWordSelected = false;
            word.IsPhraseSelected = false;
        }
        RefreshBasketMarks();

        RefreshSelectionState();
    }

    /// <summary>Reads text from an image chosen in the files app (on Android: the photo picker).</summary>
    public Task SelectImage() => SelectImage(fromPhotos: false);

    /// <summary>Reads text from an image chosen in the photo library (used on iPhone).</summary>
    public Task SelectImageFromPhotos() => SelectImage(fromPhotos: true);

    /// <summary>Lets the user pick an image and reads its text.</summary>
    /// <param name="fromPhotos">True opens the photo library, false opens the files app.</param>
    private async Task SelectImage(bool fromPhotos)
    {
        var source = scanLanguages.Current;
        if (source == null)
        {
            StatusMessage = UiLanguage.Get("Image recognition is unavailable for this source language");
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
            FileResult? file;
            if (fromPhotos)
            {
                var photos = await MediaPicker.Default.PickPhotosAsync(new MediaPickerOptions { SelectionLimit = 1 });
                file = photos?.FirstOrDefault();
            }
            else
                file = await FilePicker.Default.PickAsync(new PickOptions { FileTypes = FilePickerFileType.Images });
            if (file != null) await ScanImage(file);
#endif
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            _ = diagnostics.RecordAsync(DiagnosticEvent.ImageRecognitionFailed);
            StatusMessage = "Could not read this image. Try a JPEG or PNG.";
        }
    }

    /// <summary>Opens a picked photo.</summary>
    internal async Task ScanImage(FileResult file)
    {
        var source = scanLanguages.Current;
        if (source == null)
        {
            StatusMessage = UiLanguage.Get("Image recognition is unavailable for this source language");
            return;
        }
        using var stream = await file.OpenReadAsync();
        await ScanStream(stream, source);
    }

    /// <summary>Loads the recognized words.</summary>
    private async Task ScanStream(Stream stream, ScanLanguage language)
    {
        if (!scanLanguages.Available(language))
        {
            var page = Application.Current?.Windows.FirstOrDefault()?.Page;
            if (page == null || !await page.DisplayAlertAsync(language.Name, UiLanguage.Get("Download OCR package"),
                UiLanguage.Get("Download"), UiLanguage.Get("Cancel"))) return;
            StatusMessage = UiLanguage.Get("Preparing language…");
            try { await scanLanguages.PrepareAsync(language, download: true); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _ = diagnostics.RecordAsync(DiagnosticEvent.OcrDownloadFailed);
                System.Diagnostics.Debug.WriteLine(ex);
                StatusMessage = UiLanguage.Get("Language download failed. Try again.");
                return;
            }
        }
        var scan = await imageScanner.ReadAsync(stream, language);
        _ = diagnostics.RecordAsync(DiagnosticEvent.ImageRecognitionCompleted);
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

    /// <summary>Creates words in text order.</summary>
    internal void LoadWords(string text)
    {
        Words.Clear(); // The basket is kept: it can collect words and phrases from several images.
        RefreshSelectionState();
        CardsInProgress.Clear();
        AreCardsVisible = false;

        int index = 0;
        foreach (Match match in Regex.Matches(text, @"\p{L}+"))
        {
            Words.Add(new WordToken(match.Value, index++, match.Index, match.Length));
        }
    }

    /// <summary>Opens word selection.</summary>
    private void SelectWordMode()
    {
        SetMode(false);
    }

    /// <summary>Opens phrase selection.</summary>
    private void SelectPhraseMode()
    {
        SetMode(true);
    }

    /// <summary>Changes selection mode.</summary>
    private void SetMode(bool phraseMode)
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

    /// <summary>Toggles the current choice.</summary>
    private void ToggleToken(object? value)
    {
        if (value is not WordToken word) return;
        SetTokenSelection(new[] { word }, !word.IsSelected);
    }

    /// <summary>Selects or unselects several scanned words at once (used by drag selection).</summary>
    internal void SetTokenSelection(IEnumerable<WordToken> words, bool selected)
    {
        if (IsBusy) return;
        bool changed = false;
        foreach (var word in words)
        {
            // A word already in the basket can still become part of a phrase.
            if (word.IsSelected == selected) continue;
            if (!_isPhraseMode && word.IsInWordBasket) continue;
            if (_isPhraseMode) word.IsPhraseSelected = selected;
            else word.IsWordSelected = selected;
            changed = true;
        }
        if (changed) RefreshSelectionState();
    }

    /// <summary>Adds the current choice.</summary>
    private async void AddSelection()
    {
        if (IsBusy) return;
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

    /// <summary>Adds words and rejoins OCR fragments when the dictionary confirms the compound.</summary>
    private async Task AddWordsAsync()
    {
        var existing = WordBasketKeys();
        WordToken[] selected = Words.Where(word => word.IsWordSelected).OrderBy(word => word.Index).ToArray();
        var pair = translationLanguages.Current;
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
                StatusMessage = $"{UiLanguage.Get("Checking dictionary")}: {joined}";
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
        StatusMessage = SelectionBasket.Count > 0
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

    private async Task<string?> FindDictionaryHeadwordAsync(string candidate, string sourceLanguage,
        string targetLanguage)
    {
        string normalized = JsonlDictionaryImporter.Normalize(candidate);
        foreach (string target in new[] { targetLanguage, "und" }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var matches = await dictionary.LookupAsync(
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

    /// <summary>Adds one phrase.</summary>
    private void AddPhrase()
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

    /// <summary>Removes a basket item.</summary>
    private void RemoveSelection(object? value)
    {
        if (IsBusy || value is not SelectionItem item) return;

        SelectionBasket.Remove(item);
        if (item.Draft is { } draft)
        {
            var remaining = SelectionBasket.FirstOrDefault(entry => entry.Draft == draft);
            if (remaining != null) remaining.CreatedHere |= item.CreatedHere;
            else
            {
                CardsInProgress.Remove(draft);
                if (item.CreatedHere)
                {
                    cardLibrary.DeleteCards([draft]);
                    SaveLibrary();
                }
                    }
        }
        RefreshBasketMarks();
        RefreshSelectionState();
    }

    private void EditSelection(object? value)
    {
        if (!IsBusy && value is SelectionItem item) item.BeginEdit();
    }

    private async void SaveSelectionEdit(object? value)
    {
        if (IsBusy || value is not SelectionItem item) return;
        if (!item.CommitEdit())
        {
            StatusMessage = UiLanguage.Get("Enter a word or phrase before saving");
            return;
        }
        StatusMessage = $"{UiLanguage.Get("Updated selection")}: {item.Text}";
        if (item.Draft is not { } card ||
            (string.Equals(card.CardTitle, item.Text, StringComparison.Ordinal) && card.CardType == item.CardType)) return;

        card.PrepareForTitleRetry(item.Text, item.CardType);
        card.GenerationStatus = $"{UiLanguage.Get("Checking dictionary")}: {card.CardTitle}";
        StatusMessage = card.GenerationStatus;
        if (!SaveLibrary()) return;
        await cardCompletion.RetryCardAsync(card);
    }

    private void CancelSelectionEdit(object? value)
    {
        if (!IsBusy && value is SelectionItem item) item.CancelEdit();
    }

    /// <summary>Creates cards for everything in the selection basket and returns them.</summary>
    internal async Task<Card[]> CreateSelectionCardsAsync()
    {
        if (IsBusy) return [];
        var items = SelectionBasket.ToArray();
        await CreateCardsAsync(items, fromScan: true);
        return items.Select(item => item.Draft).OfType<Card>().DistinctBy(card => card.Id).ToArray();
    }

    /// <summary>Creates a card for typed text and returns it.</summary>
    internal async Task<Card?> CreateTextCardAsync(string text)
    {
        var item = SelectionItem.FromText(text);
        await CreateCardsAsync([item], fromScan: false);
        return item.Draft;
    }

    /// <summary>Creates or reuses cards for the given items and completes them. Only one request runs at a time.</summary>
    private async Task CreateCardsAsync(SelectionItem[] items, bool fromScan)
    {
        if (items.Length == 0)
        {
            StatusMessage = UiLanguage.Get("Add words to the selection first");
            return;
        }
        if (status.TryStartWork() is not { } token) return;

        var pair = translationLanguages.Current;
        try
        {
            PrepareCards(pair, items, fromScan);
            var batch = CardsInProgress.ToArray();
            if (batch.Length > 0)
            {
                // Only the offline dictionary is checked before the cards open; AI fills the rest in the background.
                await cardCompletion.FillFromDictionaryAsync(batch, pair, token);
                aiQueue.Add(batch.Where(card => card.NeedsEnrichment), fromScan ? ExtractedText : "");
            }
            else
                StatusMessage = UiLanguage.Get("Selected cards already have translations");
            var missingDictionary = items.Select(item => item.Draft).OfType<Card>()
                .Where(card => card.DictionaryEntryMissing).Select(card => card.DisplayText)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (missingDictionary.Length > 0)
            {
                string message = $"{UiLanguage.Get("Words not found in Kaikki")} · {string.Join(", ", missingDictionary)}";
                StatusMessage = batch.Length > 0 ? $"{StatusMessage} · {message}" : message;
            }

            foreach (var item in items) item.CreatedHere = false;
            if (fromScan) RemoveSavedFromBasket();
        }
        catch (OperationCanceledException)
        {
            StatusMessage = UiLanguage.Get("Request cancelled");
            foreach (var card in items.Select(item => item.Draft).OfType<Card>().Where(card => card.NeedsEnrichment))
                card.GenerationStatus = $"{UiLanguage.Get("Request cancelled")} · {card.CardTitle}";
        }
        catch (Exception ex)
        {
            _ = diagnostics.RecordAsync(DiagnosticEvent.CardCompletionFailed);
            System.Diagnostics.Debug.WriteLine(ex);
            StatusMessage = UiLanguage.Get("Could not check the offline dictionary.");
            foreach (var card in items.Select(item => item.Draft).OfType<Card>().Where(card => card.NeedsEnrichment))
                card.GenerationStatus = $"{StatusMessage} · {card.CardTitle}";
        }
        finally
        {
            SaveLibrary();
            AreCardsVisible = true;
            status.FinishWork();
        }
    }

    private void PrepareCards(LanguagePair pair, SelectionItem[] items, bool fromScan)
    {
        CardsInProgress.Clear();
        int itemNumber = 0;
        foreach (var item in items)
        {
            itemNumber++;
            StatusMessage = $"{UiLanguage.Get("Preparing card")} · {item.Text} ({itemNumber}/{items.Length})";
            var matches = cardLibrary.Cards.Where(existing => CardIdentity.Matches(existing, item.CardType,
                pair.SourceLanguage, pair.TargetLanguage, item.Text)).ToArray();
            bool isNew = matches.Length == 0;
            var card = isNew
                ? new Card(item.CardType, item.Text, item.SourceWords.Select(word => word.Index).ToArray())
                    { SourceLanguage = pair.SourceLanguage, TranslationLanguage = pair.TargetLanguage }
                : CardIdentity.MostComplete(matches);
            Guid? scanFolder = fromScan ? EnsureScanFolder(item.Scan ?? currentScan) : null;
            if (isNew)
            {
                cardLibrary.AddCard(card, scanFolder ?? CardFolder.RootId);
                item.CreatedHere = true;
            }
            else if (scanFolder is { } folder)
            {
                // Like before: an unfiled card moves into the scan folder instead of staying unfiled.
                bool wasUnfiled = cardLibrary.FoldersContaining(card).All(entry => entry.IsRoot);
                cardLibrary.LinkCard(card, folder);
                if (wasUnfiled) cardLibrary.UnlinkCard(card, CardFolder.RootId);
            }
            item.Draft = card;
            if (card.NeedsEnrichment)
            {
                if (!CardsInProgress.Contains(card)) CardsInProgress.Add(card);
            }
        }
    }

    /// <summary>Sends red cards (not found in the dictionary) to AI again, if an AI is available.</summary>
    internal Task RetryRedCardsAsync() => aiQueue.RetryRedCardsAsync();

    /// <summary>Called when the AI queue finished a card: items with a translated card leave the basket.</summary>
    private void AiQueueCardUpdated(Card card) => RemoveSavedFromBasket();

    /// <summary>Saves the library and shows a message when it fails.</summary>
    private bool SaveLibrary()
    {
        if (cardLibrary.TrySave()) return true;
        StatusMessage = cardLibrary.IsReadable
            ? UiLanguage.Get("Could not save cards on this device.")
            : "Could not open the saved library. Changes will stay in this session.";
        return false;
    }

    /// <summary>Shows or hides cards.</summary>
    private void ToggleCards()
    {
        AreCardsVisible = !AreCardsVisible;
    }
}
