using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace VocaLens.Mcp.Tests;

/// <summary>Starts the real server program over stdio, the way a desktop AI app does, and calls its tools.</summary>
public sealed class ServerTests
{
    private static string ServerDll => Path.Combine(AppContext.BaseDirectory, "VocaLens.Mcp.dll");

    [Fact]
    public async Task Server_OffersExactlySixTools()
    {
        using var test = new TestLibrary();
        await using McpClient client = await StartAsync(test.DataDirectory, null);

        IList<McpClientTool> tools = await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            new[] { "create_cards", "create_deck", "delete_cards", "get_cards", "get_decks", "update_cards" },
            tools.Select(tool => tool.Name).OrderBy(name => name).ToArray());
    }

    [Fact]
    public async Task Server_ReadCreateUpdateAndDeleteWithConfirmationCode()
    {
        using var test = new TestLibrary();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpClient client = await StartAsync(test.DataDirectory, null);

        JsonElement decks = await CallAsync(client, "get_decks", new Dictionary<string, object?>(), token);
        Assert.Equal(3, decks.GetArrayLength());

        JsonElement created = await CallAsync(client, "create_cards", new Dictionary<string, object?>
        {
            ["deckId"] = test.LessonDeckId,
            ["cards"] = new[] { new { word = "Rücksicht", article = "die", translation = "ملاحظه" } }
        }, token);
        string cardId = created.GetProperty("created")[0].GetProperty("cardId").GetString()!;

        JsonElement page = await CallAsync(client, "get_cards", new Dictionary<string, object?>
        {
            ["search"] = "Rücksicht",
            ["fields"] = new[] { "word", "translation", "article" }
        }, token);
        JsonElement card = page.GetProperty("cards")[0];
        Assert.Equal("ملاحظه", card.GetProperty("translation").GetString());
        string version = card.GetProperty("version").GetString()!;

        JsonElement updated = await CallAsync(client, "update_cards", new Dictionary<string, object?>
        {
            ["updates"] = new[] { new { cardId, expectedVersion = version, changes = new { plural = "Rücksichten" } } }
        }, token);
        version = updated.GetProperty("updated")[0].GetProperty("version").GetString()!;

        var toDelete = new[] { new { cardId, expectedVersion = version } };
        JsonElement preview = await CallAsync(client, "delete_cards", new Dictionary<string, object?> { ["cards"] = toDelete }, token);
        Assert.Equal("confirmation_needed", preview.GetProperty("status").GetString());
        Assert.Contains(test.ReloadFromDisk().Cards, entry => entry.Id.ToString() == cardId);

        string code = preview.GetProperty("confirmationCode").GetString()!;
        JsonElement deleted = await CallAsync(client, "delete_cards", new Dictionary<string, object?>
        {
            ["cards"] = toDelete, ["confirmationCode"] = code
        }, token);
        Assert.Equal("deleted", deleted.GetProperty("status").GetString());
        Assert.DoesNotContain(test.ReloadFromDisk().Cards, entry => entry.Id.ToString() == cardId);
    }

    [Fact]
    public async Task Server_DeleteAsksTheUserWhenTheAppSupportsIt()
    {
        using var test = new TestLibrary();
        CancellationToken token = TestContext.Current.CancellationToken;
        bool asked = false;
        bool answerYes = false;
        var handlers = new McpClientHandlers
        {
            ElicitationHandler = (request, cancellationToken) =>
            {
                asked = true;
                var content = new Dictionary<string, JsonElement> { ["delete"] = JsonSerializer.SerializeToElement(answerYes) };
                return ValueTask.FromResult(new ElicitResult { Action = "accept", Content = content });
            }
        };
        await using McpClient client = await StartAsync(test.DataDirectory, handlers);
        var toDelete = new[] { new { cardId = test.PhraseId, expectedVersion = test.VersionOf(test.PhraseId) } };

        JsonElement refused = await CallAsync(client, "delete_cards", new Dictionary<string, object?> { ["cards"] = toDelete }, token);
        Assert.True(asked);
        Assert.Equal("cancelled", refused.GetProperty("status").GetString());
        Assert.Equal(4, test.ReloadFromDisk().Cards.Count);

        answerYes = true;
        JsonElement deleted = await CallAsync(client, "delete_cards", new Dictionary<string, object?> { ["cards"] = toDelete }, token);
        Assert.Equal("deleted", deleted.GetProperty("status").GetString());
        Assert.Equal(3, test.ReloadFromDisk().Cards.Count);
    }

    [Fact]
    public async Task Server_ReportsErrorsAsToolErrors()
    {
        using var test = new TestLibrary();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpClient client = await StartAsync(test.DataDirectory, null);

        CallToolResult result = await client.CallToolAsync("get_cards",
            new Dictionary<string, object?> { ["fields"] = new[] { "nope" } }, cancellationToken: token);

        Assert.True(result.IsError);
        Assert.Contains("nope", ((TextContentBlock)result.Content[0]).Text);
    }

    [Fact]
    public async Task Server_RefusesUnknownFieldNamesWithAClearMessage()
    {
        using var test = new TestLibrary();
        CancellationToken token = TestContext.Current.CancellationToken;
        await using McpClient client = await StartAsync(test.DataDirectory, null);

        CallToolResult result = await client.CallToolAsync("update_cards", new Dictionary<string, object?>
        {
            ["updates"] = new[] { new { cardId = test.EindruckId, expectedVersion = "x", changes = new { grammar = "?" } } }
        }, cancellationToken: token);

        Assert.True(result.IsError);
        Assert.Contains("'grammar'", ((TextContentBlock)result.Content[0]).Text);
    }

    private static async Task<McpClient> StartAsync(string dataDirectory, McpClientHandlers? handlers)
    {
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "VocaLens test",
            Command = "dotnet",
            Arguments = new[] { ServerDll, "--data", dataDirectory }
        });
        var options = new McpClientOptions();
        if (handlers != null)
        {
            options.Handlers = handlers;
            options.Capabilities = new ClientCapabilities { Elicitation = new ElicitationCapability { Form = new FormElicitationCapability() } };
        }
        return await McpClient.CreateAsync(transport, options);
    }

    private static async Task<JsonElement> CallAsync(McpClient client, string tool, Dictionary<string, object?> arguments, CancellationToken token)
    {
        CallToolResult result = await client.CallToolAsync(tool, arguments, cancellationToken: token);
        string text = ((TextContentBlock)result.Content[0]).Text;
        Assert.False(result.IsError == true, text);
        return JsonDocument.Parse(text).RootElement.Clone();
    }
}
