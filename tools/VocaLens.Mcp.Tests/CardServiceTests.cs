using ModelContextProtocol;
using VocaLens.Mcp.Cards;
using VocaLens.Models;
using VocaLens.Services.Storage;
using Xunit;

namespace VocaLens.Mcp.Tests;

/// <summary>Tests for reading, creating, changing and deleting cards.</summary>
public sealed class CardServiceTests
{
    [Fact]
    public void GetCards_WithoutFields_ReturnsAllFieldsWithIdAndVersion()
    {
        using var test = new TestLibrary();
        GetCardsResult result = test.Cards.GetCards(new GetCardsRequest());

        Assert.Equal(4, result.TotalMatches);
        Assert.Null(result.NextCursor);
        Dictionary<string, object?> first = result.Cards[0];
        Assert.Contains("id", first.Keys);
        Assert.Contains("version", first.Keys);
        Assert.Contains("exampleSentences", first.Keys);
        Assert.Equal(test.Fields.ReadableFields.Count, first.Count);
    }

    [Fact]
    public void GetCards_WithFields_ReturnsOnlyThoseAndIdAndVersion()
    {
        using var test = new TestLibrary();
        GetCardsResult result = test.Cards.GetCards(new GetCardsRequest
        {
            DeckId = test.LessonDeckId,
            Fields = new List<string> { "word", "translation" }
        });

        Assert.Equal(2, result.TotalMatches);
        Assert.Equal(new[] { "id", "version", "word", "translation" }, result.Cards[0].Keys.ToArray());
    }

    [Fact]
    public void GetCards_DeckWithSubdecks_IncludesCardsBelow()
    {
        using var test = new TestLibrary();
        Assert.Equal(3, test.Cards.GetCards(new GetCardsRequest { DeckId = test.C1DeckId }).TotalMatches);
        Assert.Equal(1, test.Cards.GetCards(new GetCardsRequest { DeckId = test.C1DeckId, IncludeSubdecks = false }).TotalMatches);
    }

    [Fact]
    public void GetCards_UnknownField_IsRefused()
    {
        using var test = new TestLibrary();
        var error = Assert.Throws<McpException>(() =>
            test.Cards.GetCards(new GetCardsRequest { Fields = new List<string> { "word", "secret" } }));
        Assert.Contains("secret", error.Message);
    }

    [Fact]
    public void GetCards_Filters_SeparableMissingAndSearch()
    {
        using var test = new TestLibrary();

        GetCardsResult separable = test.Cards.GetCards(new GetCardsRequest
        {
            Filter = new CardFilter { Separable = true }, Fields = new List<string> { "word" }
        });
        Assert.Single(separable.Cards);
        Assert.Equal("aufgeben", separable.Cards[0]["word"]);

        GetCardsResult missingTranslation = test.Cards.GetCards(new GetCardsRequest
        {
            Filter = new CardFilter { MissingFields = new List<string> { "translation" } }
        });
        Assert.Single(missingTranslation.Cards);
        Assert.Equal(test.PhraseId, missingTranslation.Cards[0]["id"]);

        GetCardsResult noExamples = test.Cards.GetCards(new GetCardsRequest
        {
            Filter = new CardFilter { MissingFields = new List<string> { "anyExample" }, PartOfSpeech = "verb" }
        });
        Assert.Single(noExamples.Cards);
        Assert.Equal("verstehen", noExamples.Cards[0]["word"]);

        Assert.Single(test.Cards.GetCards(new GetCardsRequest { Search = "برداشت" }).Cards);
    }

    [Fact]
    public void GetCards_Paging_ReturnsCursorUntilTheEnd()
    {
        using var test = new TestLibrary();
        GetCardsResult first = test.Cards.GetCards(new GetCardsRequest { Limit = 3 });
        Assert.Equal(3, first.Cards.Count);
        Assert.Equal("3", first.NextCursor);

        GetCardsResult second = test.Cards.GetCards(new GetCardsRequest { Limit = 3, Cursor = first.NextCursor });
        Assert.Single(second.Cards);
        Assert.Null(second.NextCursor);
    }

    [Fact]
    public void CreateCards_SavesInDeck_AndSkipsDuplicates()
    {
        using var test = new TestLibrary();
        var cards = new List<CardInput>
        {
            new() { Word = "nachbeten", PartOfSpeech = "verb", Translation = "طوطی‌وار تکرار کردن",
                ExampleSentences = new List<ExampleSentence> { new() { Text = "Er betet nur nach.", Translation = "فقط تکرار می‌کند." } } },
            new() { Word = "in Betracht ziehen" },
            new() { Word = "Eindruck" }
        };

        CreateCardsResult result = test.Cards.CreateCards(cards, test.LessonDeckId, false);

        Assert.Equal(2, result.Created.Count);
        Assert.Single(result.SkippedDuplicates);
        Assert.Equal(test.EindruckId, result.SkippedDuplicates[0].ExistingCardId);
        Assert.True(File.Exists(result.BackupFile));

        ICardLibrary saved = test.ReloadFromDisk();
        Assert.Equal(6, saved.Cards.Count);
        Card created = saved.Cards.First(card => card.OriginalText == "nachbeten");
        Assert.Equal("fa", created.TranslationLanguage);
        Assert.Single(created.DictionaryExamples);
        Assert.Equal(CardType.Phrase, saved.Cards.First(card => card.OriginalText == "in Betracht ziehen").CardType);
        Assert.Equal(4, saved.CardsIn(Guid.Parse(test.LessonDeckId)).Count);
        Assert.Equal(result.Created[0].Version, test.Fields.Version(created));

        // Repeating the same call creates nothing new.
        CreateCardsResult again = test.Cards.CreateCards(new List<CardInput> { new() { Word = "nachbeten" } }, test.LessonDeckId, false);
        Assert.Empty(again.Created);
    }

    [Fact]
    public void CreateCards_WithoutWord_IsRefusedAndNothingIsSaved()
    {
        using var test = new TestLibrary();
        Assert.Throws<McpException>(() =>
            test.Cards.CreateCards(new List<CardInput> { new() { Word = "gut" }, new() { Translation = "x" } }, null, false));
        Assert.Equal(4, test.ReloadFromDisk().Cards.Count);
    }

    [Fact]
    public void UpdateCards_ChangesOnlyGivenFields()
    {
        using var test = new TestLibrary();
        string version = test.VersionOf(test.AufgebenId);

        UpdateCardsResult result = test.Cards.UpdateCards(new List<CardUpdate>
        {
            new() { CardId = test.AufgebenId, ExpectedVersion = version,
                Changes = new CardInput { Praeteritum = "gab auf", AuxiliaryVerb = "haben" } }
        });

        Card card = test.ReloadFromDisk().Cards.First(entry => entry.Id.ToString() == test.AufgebenId);
        Assert.Equal("gab auf", card.Praeteritum);
        Assert.Equal("haben", card.AuxiliaryVerb);
        Assert.Equal("aufgegeben", card.PartizipII);
        Assert.Equal("رها کردن", card.Translation);
        Assert.Equal(2, card.DictionaryExamples.Count);
        Assert.True(card.HasManualEdits);
        Assert.NotEqual(version, result.Updated[0].Version);
        Assert.Equal(result.Updated[0].Version, test.Fields.Version(card));
    }

    [Fact]
    public void UpdateCards_ExampleSentences_KeepsTheOtherExamplesWhenSentInFull()
    {
        using var test = new TestLibrary();
        string version = test.VersionOf(test.AufgebenId);

        test.Cards.UpdateCards(new List<CardUpdate>
        {
            new() { CardId = test.AufgebenId, ExpectedVersion = version, Changes = new CardInput
            {
                ExampleSentences = new List<ExampleSentence>
                {
                    new() { Text = "Er gibt nie auf.", Translation = "او هرگز دست نمی‌کشد." },
                    new() { Text = "Sie hat das Rauchen aufgegeben.", Translation = "او سیگار را ترک کرد." }
                }
            } }
        });

        Card card = test.ReloadFromDisk().Cards.First(entry => entry.Id.ToString() == test.AufgebenId);
        Assert.Equal(2, card.DictionaryExamples.Count);
        Assert.Equal("او هرگز دست نمی‌کشد.", card.DictionaryExamples[0].Translation);
        Assert.Equal("او سیگار را ترک کرد.", card.DictionaryExamples[1].Translation);
    }

    [Fact]
    public void UpdateCards_WrongVersion_IsRefusedAndNothingIsSaved()
    {
        using var test = new TestLibrary();
        string goodVersion = test.VersionOf(test.EindruckId);

        var error = Assert.Throws<McpException>(() => test.Cards.UpdateCards(new List<CardUpdate>
        {
            new() { CardId = test.EindruckId, ExpectedVersion = goodVersion, Changes = new CardInput { Genitive = "des Eindrucks" } },
            new() { CardId = test.AufgebenId, ExpectedVersion = "000000000000", Changes = new CardInput { Praeteritum = "gab auf" } }
        }));

        Assert.Contains("changed since you read it", error.Message);
        Assert.Null(test.ReloadFromDisk().Cards.First(entry => entry.Id.ToString() == test.EindruckId).Genitive);
    }

    [Fact]
    public void UpdateCards_ClearFieldsAndMove()
    {
        using var test = new TestLibrary();
        string version = test.VersionOf(test.EindruckId);

        test.Cards.UpdateCards(new List<CardUpdate>
        {
            new() { CardId = test.EindruckId, ExpectedVersion = version,
                ClearFields = new List<string> { "plural" }, MoveToDeckId = test.C1DeckId }
        });

        ICardLibrary saved = test.ReloadFromDisk();
        Card card = saved.Cards.First(entry => entry.Id.ToString() == test.EindruckId);
        Assert.Null(card.Plural);
        Assert.Equal("der", card.Article);
        Assert.Equal(new[] { test.C1DeckId }, saved.FoldersContaining(card).Select(folder => folder.Id.ToString()).ToArray());
    }

    [Fact]
    public void UpdateCards_ClearingAProtectedField_IsRefused()
    {
        using var test = new TestLibrary();
        string version = test.VersionOf(test.EindruckId);
        Assert.Throws<McpException>(() => test.Cards.UpdateCards(new List<CardUpdate>
        {
            new() { CardId = test.EindruckId, ExpectedVersion = version, ClearFields = new List<string> { "id" } }
        }));
    }

    [Fact]
    public void Writes_AreRefusedWhileTheAppIsOpen_ReadsStillWork()
    {
        using var test = new TestLibrary();
        test.AppCheck.Running = true;

        var error = Assert.Throws<McpException>(() =>
            test.Cards.CreateCards(new List<CardInput> { new() { Word = "neu" } }, null, false));
        Assert.Contains("close the VocaLens app", error.Message);
        Assert.Equal(4, test.Cards.GetCards(new GetCardsRequest()).TotalMatches);
    }

    [Fact]
    public void DeleteCards_RemovesCardsAndLinks()
    {
        using var test = new TestLibrary();
        var cards = new List<CardToDelete> { new() { CardId = test.PhraseId, ExpectedVersion = test.VersionOf(test.PhraseId) } };

        DeleteCardsResult result = test.Cards.DeleteCards(cards);

        Assert.Equal("deleted", result.Status);
        ICardLibrary saved = test.ReloadFromDisk();
        Assert.Equal(3, saved.Cards.Count);
        Assert.Empty(saved.CardsIn(Guid.Parse(test.C1DeckId)));
        Assert.True(File.Exists(result.BackupFile));
    }

    [Fact]
    public void DeleteCards_WrongVersion_DeletesNothing()
    {
        using var test = new TestLibrary();
        Assert.Throws<McpException>(() => test.Cards.DeleteCards(new List<CardToDelete>
        {
            new() { CardId = test.PhraseId, ExpectedVersion = test.VersionOf(test.PhraseId) },
            new() { CardId = test.EindruckId, ExpectedVersion = "wrong" }
        }));
        Assert.Equal(4, test.ReloadFromDisk().Cards.Count);
    }

    [Fact]
    public void DeleteConfirmations_WorkOnceAndOnlyForTheSameCards()
    {
        var confirmations = new DeleteConfirmations();
        var cards = new List<CardToDelete> { new() { CardId = Guid.NewGuid().ToString(), ExpectedVersion = "abc" } };
        string code = confirmations.Create(cards);

        Assert.False(confirmations.TryUse(code, new List<CardToDelete> { new() { CardId = Guid.NewGuid().ToString(), ExpectedVersion = "abc" } }));
        string second = confirmations.Create(cards);
        Assert.True(confirmations.TryUse(second, cards));
        Assert.False(confirmations.TryUse(second, cards));
    }

    [Fact]
    public void Backups_KeepOnlyTheNewest()
    {
        using var test = new TestLibrary();
        for (int i = 0; i < Storage.LibraryBackup.BackupsToKeep + 3; i++)
        {
            test.Decks.CreateDeck("Deck " + i, null);
        }
        Assert.Equal(Storage.LibraryBackup.BackupsToKeep, Directory.GetFiles(test.Paths.BackupDirectory).Length);
    }
}
