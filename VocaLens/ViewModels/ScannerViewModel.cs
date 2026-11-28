using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows.Input;
using Tesseract;

namespace VocaLens.ViewModels;

internal class ScannerViewModel : BaseViewModel
{
    private string _extractedText = string.Empty;
    private ImageSource? _selectedImage;
    private bool _areCardsVisible;

    public ScannerViewModel() // Sets up commands
    {
        SelectImageCommand = new RelayCommand(SelectImage);
        ToggleWordCommand = new RelayCommand(ToggleWord);
        TogglePhraseWordCommand = new RelayCommand(TogglePhraseWord);
        AddWordsCommand = new RelayCommand(AddWords);
        AddPhraseCommand = new RelayCommand(AddPhrase);
        RemoveWordCommand = new RelayCommand(RemoveWord);
        RemovePhraseCommand = new RelayCommand(RemovePhrase);
        CreateCardsCommand = new RelayCommand(CreateCards);
        ToggleCardsCommand = new RelayCommand(ToggleCards);
    }

    public ICommand SelectImageCommand { get; }
    public ICommand ToggleWordCommand { get; }
    public ICommand TogglePhraseWordCommand { get; }
    public ICommand AddWordsCommand { get; }
    public ICommand AddPhraseCommand { get; }
    public ICommand RemoveWordCommand { get; }
    public ICommand RemovePhraseCommand { get; }
    public ICommand CreateCardsCommand { get; }
    public ICommand ToggleCardsCommand { get; }

    public ObservableCollection<WordToken> Words { get; } = new();
    public ObservableCollection<WordToken> WordBasket { get; } = new();
    public ObservableCollection<SelectedPhrase> PhraseBasket { get; } = new();
    public ObservableCollection<CardDraft> CardDrafts { get; } = new();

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
        WordBasket.Clear();
        PhraseBasket.Clear();
        CardDrafts.Clear();
        AreCardsVisible = false;

        int index = 0;
        foreach (Match match in Regex.Matches(text, @"\p{L}+"))
        {
            Words.Add(new WordToken(match.Value, index++, match.Index, match.Length));
        }
    }

    private static void ToggleWord(object? value) // Toggles a word choice
    {
        if (value is WordToken word)
        {
            word.IsWordSelected = !word.IsWordSelected;
        }
    }

    private static void TogglePhraseWord(object? value) // Toggles a phrase choice
    {
        if (value is WordToken word)
        {
            word.IsPhraseSelected = !word.IsPhraseSelected;
        }
    }

    private void AddWords() // Adds words to the basket
    {
        foreach (WordToken word in Words.Where(word => word.IsWordSelected).OrderBy(word => word.Index))
        {
            if (!WordBasket.Contains(word))
            {
                WordBasket.Add(word);
            }
            word.IsWordSelected = false;
        }
    }

    private void AddPhrase() // Adds one phrase to the basket
    {
        WordToken[] words = Words
            .Where(word => word.IsPhraseSelected)
            .OrderBy(word => word.Index)
            .ToArray();

        if (words.Length > 1)
        {
            PhraseBasket.Add(new SelectedPhrase(words));
            foreach (WordToken word in words)
            {
                word.IsPhraseSelected = false;
            }
        }
    }

    private void RemoveWord(object? value) // Removes a word from the basket
    {
        if (value is WordToken word)
        {
            WordBasket.Remove(word);
        }
    }

    private void RemovePhrase(object? value) // Removes a phrase from the basket
    {
        if (value is SelectedPhrase phrase)
        {
            PhraseBasket.Remove(phrase);
        }
    }

    private void CreateCards() // Creates drafts from both baskets
    {
        CardDrafts.Clear();

        foreach (WordToken word in WordBasket)
        {
            CardDrafts.Add(CardDraft.FromWord(word));
        }

        foreach (SelectedPhrase phrase in PhraseBasket)
        {
            CardDrafts.Add(CardDraft.FromPhrase(phrase));
        }

        AreCardsVisible = true;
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

    public bool IsWordSelected
    {
        get => _isWordSelected;
        set
        {
            if (_isWordSelected == value) return;
            _isWordSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsWordSelected)));
        }
    }

    public bool IsPhraseSelected
    {
        get => _isPhraseSelected;
        set
        {
            if (_isPhraseSelected == value) return;
            _isPhraseSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPhraseSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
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

internal sealed class CardDraft
{
    private CardDraft(string sourceType, string originalText, string displayText, IReadOnlyList<int> wordIndexes) // Stores a card draft
    {
        SourceType = sourceType;
        OriginalText = originalText;
        DisplayText = displayText;
        WordIndexes = wordIndexes;
    }

    public string SourceType { get; }
    public string OriginalText { get; }
    public string DisplayText { get; }
    public IReadOnlyList<int> WordIndexes { get; }
    public string WordIndexesText => string.Join(", ", WordIndexes);

    public static CardDraft FromWord(WordToken word) // Creates a word draft
    {
        return new CardDraft("Word", word.Text, word.Text, new[] { word.Index });
    }

    public static CardDraft FromPhrase(SelectedPhrase phrase) // Creates a phrase draft
    {
        return new CardDraft("Phrase", phrase.Text, phrase.Text, phrase.Words.Select(word => word.Index).ToArray());
    }
}
