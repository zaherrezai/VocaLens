using VocaLens.Mcp.Cards;
using VocaLens.Mcp.Decks;
using VocaLens.Mcp.Storage;
using VocaLens.Models;
using VocaLens.Services.Storage;

namespace VocaLens.Mcp.Tests;

/// <summary>A small library in a temporary folder, saved with the app's own storage code.</summary>
internal sealed class TestLibrary : IDisposable
{
    /// <summary>Creates the folder with a "Lektion 01" deck (inside "C1") and four cards.</summary>
    public TestLibrary()
    {
        DataDirectory = Path.Combine(Path.GetTempPath(), "vocalens-mcp-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DataDirectory);

        var library = new CardLibrary(new FileCardStore(DataDirectory, () => new List<string>()));
        CardFolder c1 = library.CreateFolder(CardFolder.RootId, "C1")!;
        CardFolder lesson = library.CreateFolder(c1.Id, "Lektion 01")!;
        C1DeckId = c1.Id.ToString();
        LessonDeckId = lesson.Id.ToString();

        var aufgeben = new Card(CardType.Word, "aufgeben", Array.Empty<int>())
        {
            PartOfSpeech = "verb",
            Translation = "رها کردن",
            PartizipII = "aufgegeben",
            GrammarNotes = "trennbar: auf·geben",
            DictionaryExamples = new List<DictionaryExample>
            {
                new("Er gibt nie auf.", "او هیچ‌وقت تسلیم نمی‌شود.", "de", "fa"),
                new("Sie hat das Rauchen aufgegeben.", "او سیگار را ترک کرد.", "de", "fa")
            }
        };
        var eindruck = new Card(CardType.Word, "Eindruck", Array.Empty<int>())
        {
            PartOfSpeech = "noun", Article = "der", Plural = "Eindrücke", Translation = "تأثیر، برداشت"
        };
        var phrase = new Card(CardType.Phrase, "in Frage kommen", Array.Empty<int>()) { PartOfSpeech = "phrase" };
        var verstehen = new Card(CardType.Word, "verstehen", Array.Empty<int>())
        {
            PartOfSpeech = "verb", Translation = "فهمیدن", GrammarNotes = "untrennbar"
        };

        library.AddCard(aufgeben, lesson.Id);
        library.AddCard(eindruck, lesson.Id);
        library.AddCard(phrase, c1.Id);
        library.AddCard(verstehen, CardFolder.RootId);
        library.TrySave();

        AufgebenId = aufgeben.Id.ToString();
        EindruckId = eindruck.Id.ToString();
        PhraseId = phrase.Id.ToString();

        Paths = new LibraryPaths(DataDirectory);
        AppCheck = new FakeAppCheck();
        Fields = new CardFields();
        Access = new LibraryAccess(Paths, AppCheck, new LibraryBackup(Paths));
        Cards = new CardService(Access, Fields);
        Decks = new DeckService(Access);
    }

    public string DataDirectory { get; }
    public string C1DeckId { get; }
    public string LessonDeckId { get; }
    public string AufgebenId { get; }
    public string EindruckId { get; }
    public string PhraseId { get; }
    public LibraryPaths Paths { get; }
    public FakeAppCheck AppCheck { get; }
    public CardFields Fields { get; }
    public LibraryAccess Access { get; }
    public CardService Cards { get; }
    public DeckService Decks { get; }

    /// <summary>Loads the library from disk again, the way the app would on its next start.</summary>
    public ICardLibrary ReloadFromDisk()
    {
        return new CardLibrary(new FileCardStore(DataDirectory, () => new List<string>()));
    }

    /// <summary>Current version of a card, read from disk.</summary>
    public string VersionOf(string cardId)
    {
        Card card = ReloadFromDisk().Cards.First(entry => entry.Id.ToString() == cardId);
        return Fields.Version(card);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(DataDirectory, true);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Pretends the app is open or closed.</summary>
    internal sealed class FakeAppCheck : IAppProcessCheck
    {
        public bool Running { get; set; }

        public bool IsAppRunning()
        {
            return Running;
        }
    }
}
