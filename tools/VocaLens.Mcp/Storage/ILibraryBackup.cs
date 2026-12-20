namespace VocaLens.Mcp.Storage;

/// <summary>Saves a copy of the library before it is changed.</summary>
internal interface ILibraryBackup
{
    /// <summary>Writes a zip copy of the library folder and returns its path.</summary>
    string CreateBackup();
}
