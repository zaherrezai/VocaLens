namespace VocaLens.ViewModels;

/// <summary>State of the "type a word" dialog: the typed text and whether a card can be created from it.</summary>
internal sealed class TextCardInputViewModel(string sourceLanguage) : BaseViewModel
{
    private string text = "";

    /// <summary>Language of the typed text, used for the writing direction.</summary>
    internal string SourceLanguage { get; } = sourceLanguage;

    /// <summary>The text the user typed.</summary>
    public string Text
    {
        get => text;
        set
        {
            if (text == (value ?? "")) return;
            text = value ?? "";
            OnPropertyChanged(nameof(Text));
            OnPropertyChanged(nameof(CanCreate));
        }
    }

    /// <summary>True when there is text to create a card from.</summary>
    public bool CanCreate => !string.IsNullOrWhiteSpace(Text);

    /// <summary>The trimmed text, or null when the dialog was cancelled.</summary>
    internal string? Result { get; private set; }

    /// <summary>Remembers the typed text as the result. Returns false when there is no text.</summary>
    internal bool Accept()
    {
        if (!CanCreate) return false;
        Result = Text.Trim();
        return true;
    }
}
