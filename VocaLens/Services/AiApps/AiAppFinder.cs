namespace VocaLens.Services.AiApps;

/// <summary>
/// Finds the AI apps on this Windows computer that can start a local MCP server, by looking
/// for their settings folders. Only folders that exist count, so nothing is created for apps
/// that are not installed.
/// </summary>
internal sealed class AiAppFinder
{
    private readonly string userProfile;
    private readonly string roamingAppData;
    private readonly string localAppData;

    /// <summary>Creates the finder for the given user folders (normally %USERPROFILE%, %APPDATA% and %LOCALAPPDATA%).</summary>
    public AiAppFinder(string userProfile, string roamingAppData, string localAppData)
    {
        this.userProfile = userProfile;
        this.roamingAppData = roamingAppData;
        this.localAppData = localAppData;
    }

    /// <summary>Creates the finder for the current Windows user.</summary>
    public static AiAppFinder ForCurrentUser()
    {
        return new AiAppFinder(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
    }

    /// <summary>Returns one entry per settings file found. Claude Desktop can have more than one.</summary>
    public List<AiAppConfig> FindApps()
    {
        var apps = new List<AiAppConfig>();
        foreach (string folder in ClaudeDesktopFolders())
        {
            apps.Add(new JsonServerListConfig("Claude Desktop", Path.Combine(folder, "claude_desktop_config.json")));
        }

        string gemini = Path.Combine(userProfile, ".gemini");
        if (Directory.Exists(gemini))
        {
            apps.Add(new JsonServerListConfig("Gemini CLI", Path.Combine(gemini, "settings.json")));
        }

        string codex = Path.Combine(userProfile, ".codex");
        if (Directory.Exists(codex))
        {
            apps.Add(new CodexConfig("ChatGPT / Codex", Path.Combine(codex, "config.toml")));
        }
        return apps;
    }

    /// <summary>
    /// Claude Desktop keeps its settings in a different folder depending on how it was installed:
    /// the normal installer, the Microsoft Store package, or the newer "Claude-Data" folder.
    /// </summary>
    private List<string> ClaudeDesktopFolders()
    {
        var folders = new List<string>();
        AddIfExists(folders, Path.Combine(roamingAppData, "Claude"));

        string packages = Path.Combine(localAppData, "Packages");
        if (Directory.Exists(packages))
        {
            foreach (string package in Directory.GetDirectories(packages, "Claude_*"))
            {
                AddIfExists(folders, Path.Combine(package, "LocalCache", "Roaming", "Claude"));
            }
        }

        string claudeData = Path.Combine(localAppData, "Claude-Data");
        if (Directory.Exists(claudeData))
        {
            foreach (string folder in Directory.GetDirectories(claudeData, "claude_*"))
            {
                AddIfExists(folders, folder);
            }
        }
        return folders;
    }

    private static void AddIfExists(List<string> folders, string folder)
    {
        if (Directory.Exists(folder))
        {
            folders.Add(folder);
        }
    }
}
