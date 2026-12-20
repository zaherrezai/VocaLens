using System.Text.Json.Nodes;
using VocaLens.Services.AiApps;
using Xunit;

namespace VocaLens.Mcp.Tests;

/// <summary>Tests for writing the VocaLens entry into the settings files of AI apps.</summary>
public sealed class AiAppConfigTests : IDisposable
{
    private const string ServerExe = @"C:\Users\Someone\AppData\Local\VocaLens\Data\mcp\VocaLens.Mcp.exe";
    private readonly string folder = Path.Combine(Path.GetTempPath(), "vocalens-aiapps-" + Guid.NewGuid().ToString("N"));

    public AiAppConfigTests()
    {
        Directory.CreateDirectory(folder);
    }

    public void Dispose()
    {
        Directory.Delete(folder, true);
    }

    [Fact]
    public void JsonConfig_KeepsOtherSettingsAndServers()
    {
        string file = Path.Combine(folder, "claude_desktop_config.json");
        File.WriteAllText(file, "{ \"theme\": \"dark\", \"mcpServers\": { \"other\": { \"command\": \"x.exe\" } } }");
        var config = new JsonServerListConfig("Claude Desktop", file);

        Assert.False(config.IsConnected());
        config.Connect(ServerExe);

        JsonObject root = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        Assert.Equal("dark", (string?)root["theme"]);
        Assert.Equal("x.exe", (string?)root["mcpServers"]!["other"]!["command"]);
        Assert.Equal(ServerExe, (string?)root["mcpServers"]!["vocalens"]!["command"]);
        Assert.True(config.IsConnected());
        Assert.True(File.Exists(file + ".before-vocalens"));

        config.Disconnect();
        root = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        Assert.Null(root["mcpServers"]!["vocalens"]);
        Assert.NotNull(root["mcpServers"]!["other"]);
    }

    [Fact]
    public void JsonConfig_CreatesAMissingFile_AndRefusesABrokenOne()
    {
        string file = Path.Combine(folder, "settings.json");
        new JsonServerListConfig("Gemini CLI", file).Connect(ServerExe);
        Assert.True(new JsonServerListConfig("Gemini CLI", file).IsConnected());

        string broken = Path.Combine(folder, "broken.json");
        File.WriteAllText(broken, "[1, 2");
        Assert.ThrowsAny<Exception>(() => new JsonServerListConfig("Claude Desktop", broken).Connect(ServerExe));
        Assert.Equal("[1, 2", File.ReadAllText(broken));
    }

    [Fact]
    public void CodexConfig_AddsReplacesAndRemovesOnlyItsSection()
    {
        string file = Path.Combine(folder, "config.toml");
        File.WriteAllText(file, "model = \"gpt-5\"\n\n[mcp_servers.vocalens]\ncommand = 'old.exe'\n\n[mcp_servers.other]\ncommand = \"npx\"\n");
        var config = new CodexConfig("ChatGPT / Codex", file);

        config.Connect(ServerExe);
        string text = File.ReadAllText(file);
        Assert.Contains("model = \"gpt-5\"", text);
        Assert.Contains("[mcp_servers.other]", text);
        Assert.DoesNotContain("old.exe", text);
        Assert.Contains($"command = '{ServerExe}'", text);
        Assert.Equal(1, text.Split("[mcp_servers.vocalens]").Length - 1);

        config.Disconnect();
        text = File.ReadAllText(file);
        Assert.DoesNotContain("vocalens", text);
        Assert.Contains("[mcp_servers.other]", text);
        Assert.False(config.IsConnected());
    }

    [Fact]
    public void Finder_FindsOnlyInstalledApps()
    {
        string profile = Path.Combine(folder, "profile");
        string roaming = Path.Combine(folder, "roaming");
        string local = Path.Combine(folder, "local");
        Directory.CreateDirectory(Path.Combine(roaming, "Claude"));
        Directory.CreateDirectory(Path.Combine(local, "Packages", "Claude_abc123", "LocalCache", "Roaming", "Claude"));
        Directory.CreateDirectory(Path.Combine(local, "Claude-Data", "claude_abc123"));
        Directory.CreateDirectory(Path.Combine(profile, ".codex"));

        List<AiAppConfig> apps = new AiAppFinder(profile, roaming, local).FindApps();

        Assert.Equal(3, apps.Count(app => app.AppName == "Claude Desktop"));
        Assert.Single(apps, app => app.AppName == "ChatGPT / Codex");
        Assert.DoesNotContain(apps, app => app.AppName == "Gemini CLI");
    }
}
