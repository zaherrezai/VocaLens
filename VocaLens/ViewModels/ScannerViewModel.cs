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

    public ScannerViewModel() // Sets up commands
    {
        SelectImageCommand = new RelayCommand(SelectImage);
        ToggleWordCommand = new RelayCommand(ToggleWord);
        CreatePhraseCommand = new RelayCommand(CreatePhrase);
        TogglePhraseCommand = new RelayCommand(TogglePhrase);
        CreateCardDraftCommand = new RelayCommand(CreateCardDrafts);
    }

    public ICommand SelectImageCommand { get; }
    public ICommand ToggleWordCommand { get; }
    public ICommand CreatePhraseCommand { get; }
    public ICommand TogglePhraseCommand { get; }
    public ICommand CreateCardDraftCommand { get; }

    public ObservableCollection<WordToken> Words { get; } = new();
    public ObservableCollection<SelectedPhrase> Phrases { get; } = new();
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
        Phrases.Clear();
        CardDrafts.Clear();

        int index = 0;
        foreach (Match match in Regex.Matches(text, @"\p{L}+"))
        {
            Words.Add(new WordToken(match.Value, index++, match.Index, match.Length));
        }
    }

    private static void ToggleWord(object? value) // Toggles one word
    {
        if (value is WordToken word)
        {
            word.IsSelected = !word.IsSelected;
        }
    }

    private void CreatePhrase() // Creates a phrase from selected words
    {
        WordToken[] words = Words
            .Where(word => word.IsSelected)
            .OrderBy(word => word.Index)
            .ToArray();

        if (words.Length > 1)
        {
            Phrases.Add(new SelectedPhrase(words));
        }
    }

    private static void TogglePhrase(object? value) // Toggles one phrase
    {
        if (value is SelectedPhrase phrase)
        {
            phrase.IsSelected = !phrase.IsSelected;
        }
    }

    private void CreateCardDrafts() // Creates drafts from the selection
    {
        SelectedPhrase[] phrases = Phrases.Where(phrase => phrase.IsSelected).ToArray();
        if (phrases.Length > 0)
        {
            foreach (SelectedPhrase phrase in phrases)
            {
                CardDrafts.Add(CardDraft.FromPhrase(phrase));
            }
            return;
        }

        foreach (WordToken word in Words.Where(word => word.IsSelected))
        {
            CardDrafts.Add(CardDraft.FromWord(word));
        }
    }
}

internal sealed class WordToken : INotifyPropertyChanged
{
    private bool _isSelected;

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

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

internal sealed class SelectedPhrase : INotifyPropertyChanged
{
    private bool _isSelected;

    public SelectedPhrase(IEnumerable<WordToken> words) // Stores a word group
    {
        Words = new ObservableCollection<WordToken>(words.OrderBy(word => word.Index));
    }

    public ObservableCollection<WordToken> Words { get; }
    public string Text => string.Join(" ", Words.Select(word => word.Text));

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

internal sealed class CardDraft
{
    private CardDraft(string text, string source, IReadOnlyList<int> wordIndexes) // Stores a card draft
    {
        Text = text;
        Source = source;
        WordIndexes = wordIndexes;
    }

    public string Text { get; }
    public string Source { get; }
    public IReadOnlyList<int> WordIndexes { get; }

    public static CardDraft FromWord(WordToken word) // Creates a word draft
    {
        return new CardDraft(word.Text, "Word", new[] { word.Index });
    }

    public static CardDraft FromPhrase(SelectedPhrase phrase) // Creates a phrase draft
    {
        return new CardDraft(phrase.Text, "Phrase", phrase.Words.Select(word => word.Index).ToArray());
    }
}
