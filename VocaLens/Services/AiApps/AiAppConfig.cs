namespace VocaLens.Services.AiApps;

/// <summary>
/// The settings file of one AI app on this computer (for example Claude Desktop) in which the
/// VocaLens card tools (the local MCP server) can be registered.
/// </summary>
internal abstract class AiAppConfig
{
    /// <summary>The name of the entry VocaLens writes into the AI app's settings.</summary>
    internal const string ServerName = "vocalens";

    /// <summary>Creates the settings file description.</summary>
    protected AiAppConfig(string appName, string configFile)
    {
        AppName = appName;
        ConfigFile = configFile;
    }

    /// <summary>The AI app's name shown to the user.</summary>
    public string AppName { get; }

    /// <summary>Full path of the settings file. It may not exist yet.</summary>
    public string ConfigFile { get; }

    /// <summary>True when the settings file already has a VocaLens entry.</summary>
    public abstract bool IsConnected();

    /// <summary>Adds or updates the VocaLens entry so the AI app starts <paramref name="serverExe"/>.</summary>
    public abstract void Connect(string serverExe);

    /// <summary>Removes the VocaLens entry. Other entries stay as they are.</summary>
    public abstract void Disconnect();

    /// <summary>Copies the settings file once before VocaLens changes it, so the user can always go back.</summary>
    protected void BackUpOnce()
    {
        string backup = ConfigFile + ".before-vocalens";
        if (File.Exists(ConfigFile) && !File.Exists(backup))
        {
            File.Copy(ConfigFile, backup);
        }
    }

    /// <summary>Writes the new content through a temporary file, so a crash never leaves half a file.</summary>
    protected void WriteSafely(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigFile)!);
        string temporary = ConfigFile + ".tmp";
        File.WriteAllText(temporary, content);
        File.Move(temporary, ConfigFile, true);
    }
}
