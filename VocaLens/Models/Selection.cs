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
    public bool IsAdded => IsInWordBasket || IsInPhraseBasket;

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

/// <summary>
/// One scanned image. Its folder is created only when the first card from the image is saved,
/// so looking at images without making cards leaves no empty folders behind.
/// </summary>
internal sealed class ScanSource(string title)
{
    public string Title { get; } = title;
    public string? Folder { get; set; }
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

internal sealed class SelectionItem : INotifyPropertyChanged
{
    private string _text;
    private string _editText;
    private bool _isEditing;
    private CardType _cardType;
    private readonly WordToken[] _sourceWords;
    public bool CreatedHere { get; set; }
    public CardDraft? Draft { get; set; }
    /// <summary>The image this item was picked from; its cards go to that image's folder.</summary>
    public ScanSource? Scan { get; set; }

    private SelectionItem(CardType cardType, string text, WordToken? word, SelectedPhrase? phrase,
        IEnumerable<WordToken>? sourceWords = null) // Stores one basket item
    {
        _cardType = cardType;
        _text = text;
        _editText = text;
        Word = word;
        Phrase = phrase;
        _sourceWords = sourceWords?.OrderBy(token => token.Index).ToArray() ??
            (word == null ? phrase?.Words.ToArray() ?? [] : [word]);
    }

    public CardType CardType { get => _cardType; private set { _cardType = value; PropertyChanged?.Invoke(this, new(nameof(CardType))); } }
    public string Text { get => _text; private set { _text = value; PropertyChanged?.Invoke(this, new(nameof(Text))); } }
    public string EditText { get => _editText; set { _editText = value; PropertyChanged?.Invoke(this, new(nameof(EditText))); } }
    public bool IsEditing { get => _isEditing; private set { _isEditing = value; PropertyChanged?.Invoke(this, new(nameof(IsEditing))); } }
    public WordToken? Word { get; }
    public SelectedPhrase? Phrase { get; }
    public IReadOnlyList<WordToken> SourceWords => _sourceWords;
    public event PropertyChangedEventHandler? PropertyChanged;

    internal void BeginEdit()
    {
        EditText = Text;
        IsEditing = true;
    }

    internal bool CommitEdit()
    {
        string value = EditText.Trim();
        if (value.Length == 0) return false;
        Text = value;
        CardType = value.Any(char.IsWhiteSpace) ? CardType.Phrase : CardType.Word;
        IsEditing = false;
        return true;
    }

    internal void CancelEdit()
    {
        EditText = Text;
        IsEditing = false;
    }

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

    public static SelectionItem FromJoinedWords(IEnumerable<WordToken> words, string text) // Creates one word from split OCR tokens
    {
        return new SelectionItem(CardType.Word, text, null, null, words);
    }
}
