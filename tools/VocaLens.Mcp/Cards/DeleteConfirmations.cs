using System.Security.Cryptography;

namespace VocaLens.Mcp.Cards;

/// <inheritdoc cref="IDeleteConfirmations"/>
internal sealed class DeleteConfirmations : IDeleteConfirmations
{
    /// <summary>How long a code stays valid.</summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly Dictionary<string, PendingDelete> pending = new();
    private readonly object gate = new();

    /// <inheritdoc/>
    public string Create(List<CardToDelete> cards)
    {
        string code = RandomNumberGenerator.GetHexString(6, true);
        lock (gate)
        {
            pending[code] = new PendingDelete(Key(cards), DateTime.UtcNow + Lifetime);
        }
        return code;
    }

    /// <inheritdoc/>
    public bool TryUse(string code, List<CardToDelete> cards)
    {
        lock (gate)
        {
            if (!pending.TryGetValue(code.Trim().ToLowerInvariant(), out PendingDelete? entry))
            {
                return false;
            }
            pending.Remove(code.Trim().ToLowerInvariant());
            return entry.ExpiresAt > DateTime.UtcNow && entry.CardsKey == Key(cards);
        }
    }

    /// <summary>The same text for the same set of cards, in any order.</summary>
    private static string Key(List<CardToDelete> cards)
    {
        List<string> parts = cards
            .Select(card => NormalizeId(card.CardId) + ":" + card.ExpectedVersion.Trim().ToLowerInvariant())
            .Distinct()
            .OrderBy(part => part, StringComparer.Ordinal)
            .ToList();
        return string.Join(",", parts);
    }

    private static string NormalizeId(string id)
    {
        return Guid.TryParse(id, out Guid parsed) ? parsed.ToString() : id.Trim();
    }

    /// <summary>A code waiting to be used.</summary>
    private sealed record PendingDelete(string CardsKey, DateTime ExpiresAt);
}
