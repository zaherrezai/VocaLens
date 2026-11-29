using System.Text.Json;
using VocaLens.ViewModels;

namespace VocaLens.Services;

internal static class CardLibrary
{
    private static string LibraryPath => Path.Combine(FileSystem.AppDataDirectory, "cards.json");

    internal static List<CardDraft> Load() // Reads saved cards
    {
        if (!File.Exists(LibraryPath)) return [];
        return JsonSerializer.Deserialize<List<CardDraft>>(File.ReadAllText(LibraryPath)) ?? [];
    }

    internal static void Save(IEnumerable<CardDraft> cards) // Replaces the saved library
    {
        File.WriteAllText(LibraryPath + ".tmp", JsonSerializer.Serialize(cards));
        File.Move(LibraryPath + ".tmp", LibraryPath, true);
    }
}
