using ModelContextProtocol;
using VocaLens.Mcp.Decks;
using Xunit;

namespace VocaLens.Mcp.Tests;

/// <summary>Tests for listing and creating decks.</summary>
public sealed class DeckServiceTests
{
    [Fact]
    public void GetDecks_ListsRootFirstWithPathsAndCounts()
    {
        using var test = new TestLibrary();
        List<DeckInfo> decks = test.Decks.GetDecks();

        Assert.Equal(3, decks.Count);
        Assert.True(decks[0].IsProtected);
        Assert.Equal(4, decks[0].TotalCardCount);
        DeckInfo lesson = decks.First(deck => deck.Id == test.LessonDeckId);
        Assert.Equal("C1 / Lektion 01", lesson.Path);
        Assert.Equal(2, lesson.CardCount);
        Assert.Equal(3, decks.First(deck => deck.Id == test.C1DeckId).TotalCardCount);
    }

    [Fact]
    public void CreateDeck_CreatesInsideParent_AndRefusesSameName()
    {
        using var test = new TestLibrary();
        DeckInfo deck = test.Decks.CreateDeck("Lektion 02", test.C1DeckId);

        Assert.Equal("C1 / Lektion 02", deck.Path);
        Assert.Contains(test.ReloadFromDisk().ChildFolders(Guid.Parse(test.C1DeckId)), folder => folder.Name == "Lektion 02");
        Assert.Throws<McpException>(() => test.Decks.CreateDeck("lektion 02", test.C1DeckId));
    }
}
