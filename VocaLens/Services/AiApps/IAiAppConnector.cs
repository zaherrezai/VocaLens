namespace VocaLens.Services.AiApps;

/// <summary>The result for one AI app after connecting or disconnecting.</summary>
internal sealed record AiAppResult(string AppName, bool Success, string? Error);

/// <summary>
/// Connects AI apps on this computer (Claude Desktop, Gemini CLI, ChatGPT / Codex) to the VocaLens card
/// tools. The tools run only on this computer: no card is sent anywhere until the user asks the AI
/// app about their cards. Windows only.
/// </summary>
internal interface IAiAppConnector
{
    /// <summary>True on Windows when the card tools are part of this installation.</summary>
    bool IsSupported { get; }

    /// <summary>Names of the AI apps found on this computer, each with "connected" or not.</summary>
    IReadOnlyList<(string AppName, bool IsConnected)> FindApps();

    /// <summary>Installs the card tools next to the library and registers them in every AI app found.</summary>
    IReadOnlyList<AiAppResult> ConnectAll();

    /// <summary>Removes the VocaLens entry from every AI app found.</summary>
    IReadOnlyList<AiAppResult> DisconnectAll();

    /// <summary>After an app update, replaces the installed card tools with the new version. Errors are ignored.</summary>
    void UpdateInstalledServer();
}
