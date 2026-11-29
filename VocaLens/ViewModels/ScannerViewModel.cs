using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Input;
using Tesseract;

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
    private bool _cancelledByUser;
    private static readonly HttpClient GeminiClient = new() { Timeout = Timeout.InfiniteTimeSpan };

    public ScannerViewModel() // Sets up commands
    {
        SelectImageCommand = new RelayCommand(SelectImage);
        SelectWordModeCommand = new RelayCommand(SelectWordMode);
        SelectPhraseModeCommand = new RelayCommand(SelectPhraseMode);
        ToggleTokenCommand = new RelayCommand(ToggleToken);
        AddSelectionCommand = new RelayCommand(AddSelection);
        RemoveSelectionCommand = new RelayCommand(RemoveSelection);
        CreateCardsCommand = new RelayCommand(CreateCards);
        ToggleCardsCommand = new RelayCommand(ToggleCards);
        EnrichCardsCommand = new RelayCommand(EnrichCards);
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
    public ICommand EnrichCardsCommand { get; }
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
    public ObservableCollection<CardDraft> Library { get; } = new();
    private bool libraryReadable = true;
    private static string LibraryPath => Path.Combine(FileSystem.AppDataDirectory, "cards.json");

    private void RestoreLibrary() // Loads saved cards
    {
        try
        {
            if (!File.Exists(LibraryPath)) return;
            var cards = JsonSerializer.Deserialize<List<CardDraft>>(File.ReadAllText(LibraryPath));
            foreach (var card in cards ?? []) Library.Add(card);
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
            File.WriteAllText(LibraryPath + ".tmp", JsonSerializer.Serialize(Library));
            File.Move(LibraryPath + ".tmp", LibraryPath, true);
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
        FileResult? file = await FilePicker.Default.PickAsync(new PickOptions { FileTypes = FilePickerFileType.Images });
        if (file != null) await ScanImage(file);
    }

    internal async Task ScanImage(FileResult file) // Scans a selected or captured image
    {
        using var input = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer);
        var pixels = buffer.ToArray();
        string tessdataPath = Path.Combine(FileSystem.AppDataDirectory, "tessdata");
        Directory.CreateDirectory(tessdataPath);

        using var sourceStream = await FileSystem.OpenAppPackageFileAsync("tessdata/deu.traineddata");
        string filePath = Path.Combine(tessdataPath, "deu.traineddata");
        using (var destinationStream = File.Create(filePath))
        {
            await sourceStream.CopyToAsync(destinationStream);
        }

        using var engine = new TesseractEngine(tessdataPath, "deu", EngineMode.Default);
        using var img = Pix.LoadFromMemory(pixels);
        using var page = engine.Process(img);
        var recognized = new System.Text.StringBuilder();
        LoadWords(string.Empty);
        ScanWidth = img.Width;
        ScanHeight = img.Height;
        using var iterator = page.GetIterator();
        iterator.Begin();
        do
        {
            var raw = iterator.GetText(PageIteratorLevel.Word)?.Trim();
            if (string.IsNullOrEmpty(raw) || !iterator.TryGetBoundingBox(PageIteratorLevel.Word, out var box)) continue;
            if (recognized.Length > 0) recognized.Append(' ');
            int start = recognized.Length;
            recognized.Append(raw);
            var match = Regex.Match(raw, @"\p{L}+(?:[-’']\p{L}+)*");
            if (match.Success)
                Words.Add(new WordToken(match.Value, Words.Count, start + match.Index, match.Length)
                {
                    Bounds = new Microsoft.Maui.Graphics.Rect(box.X1, box.Y1, box.Width, box.Height),
                    IsPhraseMode = IsPhraseMode
                });
        } while (iterator.Next(PageIteratorLevel.Word));
        ExtractedText = recognized.ToString();
        SelectedImage = ImageSource.FromStream(() => new MemoryStream(pixels, false));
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
        foreach (WordToken word in Words.Where(word => word.IsWordSelected).OrderBy(word => word.Index))
        {
            SelectionBasket.Add(SelectionItem.FromWord(word));
            word.IsInWordBasket = true;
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

        SelectionBasket.Add(SelectionItem.FromPhrase(new SelectedPhrase(words)));
        foreach (WordToken word in words)
        {
            word.IsInPhraseBasket = true;
            word.IsPhraseSelected = false;
        }
    }

    private void RemoveSelection(object? value) // Removes a basket item
    {
        if (value is not SelectionItem item) return;

        SelectionBasket.Remove(item);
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

    private void CreateCards() // Creates drafts from the basket
    {
        if (IsEnriching) return;
        CardDrafts.Clear();
        foreach (SelectionItem item in SelectionBasket)
        {
            item.Draft ??= item.Word != null
                ? CardDraft.FromWord(item.Word)
                : CardDraft.FromPhrase(item.Phrase!);
            CardDrafts.Add(item.Draft);
            if (!Library.Contains(item.Draft)) Library.Add(item.Draft);
        }

        SaveLibrary();
        AreCardsVisible = true;
        OnPropertyChanged(nameof(CardsJson));
    }

    private void ToggleCards() // Shows or hides cards
    {
        AreCardsVisible = !AreCardsVisible;
    }
}
