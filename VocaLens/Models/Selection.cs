using System.Collections.ObjectModel;
using System.ComponentModel;

namespace VocaLens.Models;

/// <summary>One word recognized in a scanned image, with its position and selection state.</summary>
internal sealed class WordToken : INotifyPropertyChanged
{
    public Microsoft.Maui.Graphics.Rect Bounds { get; init; }
    private bool _isWordSelected;
    private bool _isPhraseSelected;
    private bool _isInWordBasket;
    private bool _isInPhraseBasket;
    private bool _isPhraseMode;

    /// <summary>Stores one word occurrence.</summary>
    public WordToken(string text, int index, int start, int length)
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

    /// <summary>Updates token styles.</summary>
    private void Changed(params string[] names)
    {
        foreach (string name in names)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}

/// <summary>A phrase the user built from several scanned words.</summary>
/// <summary>
/// One scanned image. Its folder is created only when the first card from the image is saved,
/// so looking at images without making cards leaves no empty folders behind.
/// </summary>
internal sealed class ScanSource
{
    public ScanSource(string title)
    {
        Title = title;
    }

    /// <summary>Folder name, taken from the first line of the image.</summary>
    public string Title { get; }

    /// <summary>The folder of this image, once a card from it was saved.</summary>
    public Guid? FolderId { get; set; }
}

internal sealed class SelectedPhrase
{
    /// <summary>Stores a word group.</summary>
    public SelectedPhrase(IEnumerable<WordToken> words)
    {
        Words = new ObservableCollection<WordToken>(words.OrderBy(word => word.Index));
    }

    public ObservableCollection<WordToken> Words { get; }
    public string Text => string.Join(" ", Words.Select(word => word.Text));
}

/// <summary>One entry of the selection basket (a word or phrase waiting to become a card); it can be edited before the card is made.</summary>
internal sealed class SelectionItem : INotifyPropertyChanged
{
    private string _text;
    private string _editText;
    private bool _isEditing;
    private CardType _cardType;
    private readonly WordToken[] _sourceWords;
    public bool CreatedHere { get; set; }
    public Card? Draft { get; set; }
    /// <summary>The image this item was picked from; its card goes to that image's folder.</summary>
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

    /// <summary>Starts editing the text of this basket entry.</summary>
    internal void BeginEdit()
    {
        EditText = Text;
        IsEditing = true;
    }

    /// <summary>Keeps the edited text. Returns false when the text is empty.</summary>
    internal bool CommitEdit()
    {
        string value = EditText.Trim();
        if (value.Length == 0) return false;
        Text = value;
        CardType = value.Any(char.IsWhiteSpace) ? CardType.Phrase : CardType.Word;
        IsEditing = false;
        return true;
    }

    /// <summary>Drops the edited text.</summary>
    internal void CancelEdit()
    {
        EditText = Text;
        IsEditing = false;
    }

    /// <summary>Creates a basket entry from typed text (word or phrase is detected from spaces).</summary>
    internal static SelectionItem FromText(string text) =>
        new(text.Any(char.IsWhiteSpace) ? CardType.Phrase : CardType.Word, text, null, null);

    /// <summary>Creates a word item.</summary>
    public static SelectionItem FromWord(WordToken word)
    {
        return new SelectionItem(CardType.Word, word.Text, word, null);
    }

    /// <summary>Creates a phrase item.</summary>
    public static SelectionItem FromPhrase(SelectedPhrase phrase)
    {
        return new SelectionItem(CardType.Phrase, phrase.Text, null, phrase);
    }

    /// <summary>Creates one word from split OCR tokens.</summary>
    public static SelectionItem FromJoinedWords(IEnumerable<WordToken> words, string text)
    {
        return new SelectionItem(CardType.Word, text, null, null, words);
    }
}
