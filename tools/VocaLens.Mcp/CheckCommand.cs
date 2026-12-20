using VocaLens.Mcp.Storage;
using VocaLens.Services.Storage;

namespace VocaLens.Mcp;

/// <summary>
/// "VocaLens.Mcp.exe --check": prints where the library is and how many cards and decks it has,
/// so the setup can be tested in a terminal without an AI app.
/// </summary>
internal static class CheckCommand
{
    /// <summary>Prints the check result. Returns 0 when the library was found and read.</summary>
    internal static int Run(LibraryPaths paths)
    {
        if (!paths.LibraryExists)
        {
            Console.WriteLine("VocaLens library: NOT FOUND");
            Console.WriteLine("Data folder: " + (paths.DataDirectory ?? "(none)"));
            Console.WriteLine("Open VocaLens once, or pass --data \"<folder that contains library\\folders.json>\".");
            return 1;
        }

        var library = new CardLibrary(new FileCardStore(paths.DataDirectory!, () => new List<string>()));
        Console.WriteLine("VocaLens library: OK");
        Console.WriteLine("Data folder: " + paths.DataDirectory);
        Console.WriteLine("Cards: " + library.Cards.Count);
        Console.WriteLine("Decks: " + library.Descendants(Models.CardFolder.RootId).Count);
        Console.WriteLine("Unreadable card files: " + library.UnreadableCardCount);
        Console.WriteLine("VocaLens app running: " + (new AppProcessCheck().IsAppRunning() ? "yes (changes are refused until it is closed)" : "no"));
        return library.IsReadable ? 0 : 1;
    }
}
