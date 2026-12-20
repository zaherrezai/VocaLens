namespace VocaLens.Services.AiApps;

/// <summary>
/// The TOML settings file of the ChatGPT desktop app and Codex (~/.codex/config.toml):
/// <code>
/// [mcp_servers.vocalens]
/// command = 'C:\...\VocaLens.Mcp.exe'
/// </code>
/// Only the VocaLens section is added, replaced or removed; every other line stays as it is.
/// </summary>
internal sealed class CodexConfig : AiAppConfig
{
    private const string SectionHeader = "[mcp_servers." + ServerName + "]";

    /// <summary>Creates the description of the Codex settings file.</summary>
    public CodexConfig(string appName, string configFile) : base(appName, configFile)
    {
    }

    /// <inheritdoc/>
    public override bool IsConnected()
    {
        return File.Exists(ConfigFile) && ReadLines().Any(line => line.Trim() == SectionHeader);
    }

    /// <inheritdoc/>
    public override void Connect(string serverExe)
    {
        if (serverExe.Contains('\''))
        {
            throw new InvalidDataException("The server path must not contain a ' character.");
        }

        List<string> lines = File.Exists(ConfigFile) ? RemoveSection(ReadLines()) : new List<string>();
        while (lines.Count > 0 && lines[lines.Count - 1].Trim().Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }
        if (lines.Count > 0)
        {
            lines.Add("");
        }
        lines.Add(SectionHeader);
        // A literal string ('...') keeps the backslashes of a Windows path as they are.
        lines.Add($"command = '{serverExe}'");

        BackUpOnce();
        WriteSafely(string.Join(Environment.NewLine, lines) + Environment.NewLine);
    }

    /// <inheritdoc/>
    public override void Disconnect()
    {
        if (!IsConnected())
        {
            return;
        }
        BackUpOnce();
        WriteSafely(string.Join(Environment.NewLine, RemoveSection(ReadLines())) + Environment.NewLine);
    }

    private List<string> ReadLines()
    {
        return File.ReadAllLines(ConfigFile).ToList();
    }

    /// <summary>Removes the VocaLens section: its header and every line up to the next section header.</summary>
    private static List<string> RemoveSection(List<string> lines)
    {
        var result = new List<string>();
        bool insideSection = false;
        foreach (string line in lines)
        {
            string trimmed = line.Trim();
            if (trimmed == SectionHeader)
            {
                insideSection = true;
                continue;
            }
            if (insideSection && trimmed.StartsWith('['))
            {
                insideSection = false;
            }
            if (!insideSection)
            {
                result.Add(line);
            }
        }
        return result;
    }
}
