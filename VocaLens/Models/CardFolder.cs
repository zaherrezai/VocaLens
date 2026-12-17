namespace VocaLens.Models;

/// <summary>
/// A node in the card library tree. Folders can contain other folders and cards at any depth.
/// Cards are stored once and linked by id, so the same card can appear in several folders.
/// </summary>
internal sealed class CardFolder
{
    /// <summary>The id of the invisible top-level folder that holds every other folder.</summary>
    internal static readonly Guid RootId = Guid.Empty;

    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    /// <summary>Null only for the root folder.</summary>
    public Guid? ParentId { get; set; }
    public FolderKind Kind { get; set; } = FolderKind.Personal;
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;
    /// <summary>Cards linked to this folder, in insertion order.</summary>
    public List<Guid> CardIds { get; set; } = [];

    internal bool IsRoot => Id == RootId;
}

/// <summary>Who created a folder.</summary>
internal enum FolderKind
{
    /// <summary>Created by the user.</summary>
    Personal,
    /// <summary>Created automatically for an image scan.</summary>
    Scan
}
