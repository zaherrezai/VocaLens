using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Input;
using Tesseract;

namespace VocaLens.ViewModels;

internal class ScannerViewModel : BaseViewModel
{
    private string _extractedText = string.Empty;
    private ImageSource? _selectedImage;
    private bool _areCardsVisible;
    private bool _isPhraseMode;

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
    }

    public ICommand SelectImageCommand { get; }
    public ICommand SelectWordModeCommand { get; }
    public ICommand SelectPhraseModeCommand { get; }
    public ICommand ToggleTokenCommand { get; }
    public ICommand AddSelectionCommand { get; }
    public ICommand RemoveSelectionCommand { get; }
    public ICommand CreateCardsCommand { get; }
    public ICommand ToggleCardsCommand { get; }

    public ObservableCollection<WordToken> Words { get; } = new();
    public ObservableCollection<SelectionItem> SelectionBasket { get; } = new();
    public ObservableCollection<CardDraft> CardDrafts { get; } = new();
    public string CardsJson => JsonSerializer.Serialize(
        CardDrafts,
        new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        });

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
        FileResult? file = await FilePicker.Default.PickAsync();
        if (file == null) return;

        SelectedImage = ImageSource.FromFile(file.FullPath);
        string tessdataPath = Path.Combine(FileSystem.AppDataDirectory, "tessdata");
        Directory.CreateDirectory(tessdataPath);

        using var sourceStream = await FileSystem.OpenAppPackageFileAsync("tessdata/deu.traineddata");
        string filePath = Path.Combine(tessdataPath, "deu.traineddata");
        using (var destinationStream = File.Create(filePath))
        {
            await sourceStream.CopyToAsync(destinationStream);
        }

        using var engine = new TesseractEngine(tessdataPath, "deu", EngineMode.Default);
        using var img = Pix.LoadFromFile(file.FullPath);
        using var page = engine.Process(img);
        ExtractedText = page.GetText();
        LoadWords(ExtractedText);
    }

    internal void LoadWords(string text) // Creates words in text order
    {
        Words.Clear();
        SelectionBasket.Clear();
        CardDrafts.Clear();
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
        CardDrafts.Clear();
        foreach (SelectionItem item in SelectionBasket)
        {
            CardDrafts.Add(item.Word != null
                ? CardDraft.FromWord(item.Word)
                : CardDraft.FromPhrase(item.Phrase!));
        }

        AreCardsVisible = true;
        OnPropertyChanged(nameof(CardsJson));
    }

    private void ToggleCards() // Shows or hides cards
    {
        AreCardsVisible = !AreCardsVisible;
    }
}

internal sealed class WordToken : INotifyPropertyChanged
{
    private bool _isWordSelected;
    private bool _isPhraseSelected;
    private bool _isInWordBasket;
    private bool _isInPhraseBasket;
    private bool _isPhraseMode;

    public WordToken(string text, int index, int start, int length) // Stores one word occurrence
    {
        Text = text;
        Index = index;
        Start = start;
        Length = length;
    }

    public string Text { get; }
    public int Index { get; }
    public int Start { get; }
    public int Length { get; }
    public bool IsSelected => _isPhraseMode ? IsPhraseSelected : IsWordSelected;
    public bool IsAdded => _isPhraseMode ? IsInPhraseBasket : IsInWordBasket;

    public bool IsPhraseMode
    {
        get => _isPhraseMode;
        set
        {
            if (_isPhraseMode == value) return;
            _isPhraseMode = value;
            Changed(nameof(IsPhraseMode), nameof(IsSelected), nameof(IsAdded));
        }
    }

    public bool IsWordSelected
    {
        get => _isWordSelected;
        set
        {
            if (_isWordSelected == value) return;
            _isWordSelected = value;
            Changed(nameof(IsWordSelected), nameof(IsSelected));
        }
    }

    public bool IsPhraseSelected
    {
        get => _isPhraseSelected;
        set
        {
            if (_isPhraseSelected == value) return;
            _isPhraseSelected = value;
            Changed(nameof(IsPhraseSelected), nameof(IsSelected));
        }
    }

    public bool IsInWordBasket
    {
        get => _isInWordBasket;
        set
        {
            if (_isInWordBasket == value) return;
            _isInWordBasket = value;
            Changed(nameof(IsInWordBasket), nameof(IsAdded));
        }
    }

    public bool IsInPhraseBasket
    {
        get => _isInPhraseBasket;
        set
        {
            if (_isInPhraseBasket == value) return;
            _isInPhraseBasket = value;
            Changed(nameof(IsInPhraseBasket), nameof(IsAdded));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Changed(params string[] names) // Updates token styles
    {
        foreach (string name in names)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}

internal sealed class SelectedPhrase
{
    public SelectedPhrase(IEnumerable<WordToken> words) // Stores a word group
    {
        Words = new ObservableCollection<WordToken>(words.OrderBy(word => word.Index));
    }

    public ObservableCollection<WordToken> Words { get; }
    public string Text => string.Join(" ", Words.Select(word => word.Text));
}

internal sealed class SelectionItem
{
    private SelectionItem(CardType cardType, string text, WordToken? word, SelectedPhrase? phrase) // Stores one basket item
    {
        CardType = cardType;
        Text = text;
        Word = word;
        Phrase = phrase;
    }

    public CardType CardType { get; }
    public string Text { get; }
    public WordToken? Word { get; }
    public SelectedPhrase? Phrase { get; }

    public static SelectionItem FromWord(WordToken word) // Creates a word item
    {
        return new SelectionItem(CardType.Word, word.Text, word, null);
    }

    public static SelectionItem FromPhrase(SelectedPhrase phrase) // Creates a phrase item
    {
        return new SelectionItem(CardType.Phrase, phrase.Text, null, phrase);
    }
}

internal sealed class CardDraft
{
    private CardDraft(CardType cardType, string originalText, IReadOnlyList<int> wordIndexes) // Stores a card draft
    {
        Id = Guid.NewGuid();
        CardType = cardType;
        OriginalText = originalText;
        WordIndexes = wordIndexes;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; }
    public string OriginalText { get; }
    public string? CorrectedText { get; set; }
    public string? Lemma { get; set; }
    public CardType CardType { get; }
    public string? PartOfSpeech { get; set; }
    public string? Translation { get; set; }
    public string? Definition { get; set; }
    public string? ColloquialMeaning { get; set; }
    public List<string> Synonyms { get; set; } = new();
    public List<string> Antonyms { get; set; } = new();
    public List<string> Examples { get; set; } = new();
    public string? Article { get; set; }
    public string? Plural { get; set; }
    public string? PartizipII { get; set; }
    public string? Praeteritum { get; set; }
    public string? AuxiliaryVerb { get; set; }
    public List<string> Prepositions { get; set; } = new();
    public string? LanguageLevel { get; set; }
    public string? GrammarNotes { get; set; }
    public bool IsFavorite { get; set; }
    public int? Difficulty { get; set; }
    public DateTimeOffset CreatedAt { get; }
    public List<string> Categories { get; set; } = new();
    public List<string> Tags { get; set; } = new();
    public IReadOnlyList<int> WordIndexes { get; }
    [JsonIgnore]
    public string DisplayText => CorrectedText ?? OriginalText;
    [JsonIgnore]
    public string WordIndexesText => string.Join(", ", WordIndexes);
    [JsonIgnore]
    public string CorrectedTextDisplay => Show(CorrectedText);
    [JsonIgnore]
    public string LemmaDisplay => Show(Lemma);
    [JsonIgnore]
    public string PartOfSpeechDisplay => Show(PartOfSpeech);
    [JsonIgnore]
    public string TranslationDisplay => Show(Translation);
    [JsonIgnore]
    public string DefinitionDisplay => Show(Definition);
    [JsonIgnore]
    public string ColloquialMeaningDisplay => Show(ColloquialMeaning);
    [JsonIgnore]
    public string SynonymsDisplay => Show(Synonyms);
    [JsonIgnore]
    public string AntonymsDisplay => Show(Antonyms);
    [JsonIgnore]
    public string ExamplesDisplay => Show(Examples);
    [JsonIgnore]
    public string ArticleDisplay => Show(Article);
    [JsonIgnore]
    public string PluralDisplay => Show(Plural);
    [JsonIgnore]
    public string PartizipIIDisplay => Show(PartizipII);
    [JsonIgnore]
    public string PraeteritumDisplay => Show(Praeteritum);
    [JsonIgnore]
    public string AuxiliaryVerbDisplay => Show(AuxiliaryVerb);
    [JsonIgnore]
    public string PrepositionsDisplay => Show(Prepositions);
    [JsonIgnore]
    public string LanguageLevelDisplay => Show(LanguageLevel);
    [JsonIgnore]
    public string GrammarNotesDisplay => Show(GrammarNotes);
    [JsonIgnore]
    public string DifficultyDisplay => Difficulty?.ToString() ?? "Not generated";
    [JsonIgnore]
    public string CategoriesDisplay => Show(Categories);
    [JsonIgnore]
    public string TagsDisplay => Show(Tags);

    public static CardDraft FromWord(WordToken word) // Creates a word draft
    {
        return new CardDraft(CardType.Word, word.Text, new[] { word.Index });
    }

    public static CardDraft FromPhrase(SelectedPhrase phrase) // Creates a phrase draft
    {
        return new CardDraft(CardType.Phrase, phrase.Text, phrase.Words.Select(word => word.Index).ToArray());
    }

    private static string Show(string? value) // Formats an empty value
    {
        return string.IsNullOrWhiteSpace(value) ? "Not generated" : value;
    }

    private static string Show(IEnumerable<string> values) // Formats an empty list
    {
        string text = string.Join(", ", values);
        return string.IsNullOrWhiteSpace(text) ? "Not generated" : text;
    }
}

internal enum CardType
{
    Word,
    Phrase
}
