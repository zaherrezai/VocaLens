using System.Text.Json;
using VocaLens.ViewModels;

namespace VocaLens.Services;

internal static class CardLibrary
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(400);
    private static readonly object WriteGate = new();
    private static Func<string>? pendingSnapshot;
    private static CancellationTokenSource? pendingDelay;
    private static long nextVersion;
    private static long writtenVersion;

    private static string LibraryPath => Path.Combine(FileSystem.AppDataDirectory, "cards.json");

    internal static List<CardDraft> Load() // Reads saved cards
    {
        Flush();
        if (!File.Exists(LibraryPath)) return [];
        return JsonSerializer.Deserialize<List<CardDraft>>(File.ReadAllText(LibraryPath)) ?? [];
    }

    /// <summary>Replaces the saved library now. Use when the caller must know whether it worked.</summary>
    internal static void Save(IEnumerable<CardDraft> cards)
    {
        CancelPending();
        Write(JsonSerializer.Serialize(cards), Interlocked.Increment(ref nextVersion));
    }

    /// <summary>
    /// Saves the library a moment later, off the UI thread. A burst of edits (rating, moving folders,
    /// enriching cards) produces one write instead of one per tap. Call on the UI thread.
    /// </summary>
    internal static void SaveSoon(IEnumerable<CardDraft> cards, Action? failed = null)
    {
        CancelPending();
        pendingSnapshot = () => JsonSerializer.Serialize(cards);
        var delay = pendingDelay = new CancellationTokenSource();
        _ = SaveAfterDelayAsync(delay, failed);
    }

    /// <summary>Writes a pending save immediately, for example when the app goes to the background.</summary>
    internal static void Flush()
    {
        var snapshot = pendingSnapshot;
        if (snapshot == null) return;
        CancelPending();
        try { Write(snapshot(), Interlocked.Increment(ref nextVersion)); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
    }

    private static async Task SaveAfterDelayAsync(CancellationTokenSource delay, Action? failed)
    {
        try { await Task.Delay(SaveDelay, delay.Token); }
        catch (OperationCanceledException) { return; }
        if (!ReferenceEquals(delay, pendingDelay) || pendingSnapshot is not { } snapshot) return;
        pendingSnapshot = null;
        pendingDelay = null;
        try
        {
            // Serialize here (UI thread) so no card changes while it is read; only the disk write moves away.
            string json = snapshot();
            long version = Interlocked.Increment(ref nextVersion);
            await Task.Run(() => Write(json, version));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            failed?.Invoke(); // Back on the UI thread here.
        }
    }

    private static void CancelPending()
    {
        pendingDelay?.Cancel();
        pendingDelay = null;
        pendingSnapshot = null;
    }

    private static void Write(string json, long version)
    {
        lock (WriteGate)
        {
            if (version < writtenVersion) return; // A newer save already reached the disk.
            File.WriteAllText(LibraryPath + ".tmp", json);
            File.Move(LibraryPath + ".tmp", LibraryPath, true);
            writtenVersion = version;
        }
    }
}
