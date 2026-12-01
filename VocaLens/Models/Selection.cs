using System.Collections.ObjectModel;
using System.ComponentModel;

namespace VocaLens.ViewModels;

internal sealed class WordToken : INotifyPropertyChanged
{
    public Microsoft.Maui.Graphics.Rect Bounds { get; init; }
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
    public bool CreatedHere { get; set; }
    public CardDraft? Draft { get; set; }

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

    internal static SelectionItem FromText(string text) =>
        new(text.Any(char.IsWhiteSpace) ? CardType.Phrase : CardType.Word, text, null, null);

    public static SelectionItem FromWord(WordToken word) // Creates a word item
    {
        return new SelectionItem(CardType.Word, word.Text, word, null);
    }

    public static SelectionItem FromPhrase(SelectedPhrase phrase) // Creates a phrase item
    {
        return new SelectionItem(CardType.Phrase, phrase.Text, null, phrase);
    }
}
