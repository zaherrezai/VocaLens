using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VocaLens.Services.AiApps;

/// <summary>
/// A JSON settings file with an "mcpServers" list, used by Claude Desktop and Gemini CLI:
/// <code>{ "mcpServers": { "vocalens": { "command": "C:\\...\\VocaLens.Mcp.exe" } } }</code>
/// Everything else in the file is kept.
/// </summary>
internal sealed class JsonServerListConfig : AiAppConfig
{
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Creates the description of one JSON settings file.</summary>
    public JsonServerListConfig(string appName, string configFile) : base(appName, configFile)
    {
    }

    /// <inheritdoc/>
    public override bool IsConnected()
    {
        if (!File.Exists(ConfigFile))
        {
            return false;
        }
        JsonObject root = ReadRoot();
        return root["mcpServers"] is JsonObject servers && servers[ServerName] != null;
    }

    /// <inheritdoc/>
    public override void Connect(string serverExe)
    {
        JsonObject root = File.Exists(ConfigFile) ? ReadRoot() : new JsonObject();
        if (root["mcpServers"] is not JsonObject servers)
        {
            servers = new JsonObject();
            root["mcpServers"] = servers;
        }
        servers[ServerName] = new JsonObject { ["command"] = serverExe };

        BackUpOnce();
        WriteSafely(root.ToJsonString(WriteOptions));
    }

    /// <inheritdoc/>
    public override void Disconnect()
    {
        if (!File.Exists(ConfigFile))
        {
            return;
        }
        JsonObject root = ReadRoot();
        if (root["mcpServers"] is JsonObject servers && servers.Remove(ServerName))
        {
            BackUpOnce();
            WriteSafely(root.ToJsonString(WriteOptions));
        }
    }

    /// <summary>Reads the file. A file that is not a JSON object is never overwritten.</summary>
    private JsonObject ReadRoot()
    {
        string text = File.ReadAllText(ConfigFile);
        if (string.IsNullOrWhiteSpace(text))
        {
            return new JsonObject();
        }
        JsonNode? node = JsonNode.Parse(text, null, ReadOptions);
        if (node is not JsonObject root)
        {
            throw new InvalidDataException($"{ConfigFile} is not a JSON object.");
        }
        return root;
    }
}
