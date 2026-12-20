using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VocaLens.Mcp.Cards;
using VocaLens.Mcp.Decks;
using VocaLens.Mcp.Storage;
using VocaLens.Mcp.Tools;

namespace VocaLens.Mcp;

/// <summary>
/// Starts the local VocaLens MCP server. A desktop AI app starts this program and talks to it
/// over standard input and output. Nothing is opened on the network.
/// </summary>
internal static class Program
{
    /// <summary>Entry point. Use "--check" to only print where the library is and how many cards it has.</summary>
    private static async Task<int> Main(string[] args)
    {
        LibraryPaths paths = LibraryPaths.Find(args);

        if (args.Contains("--check"))
        {
            return CheckCommand.Run(paths);
        }

        HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

        // Standard output belongs to the MCP protocol, so every log line goes to standard error.
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

        builder.Services.AddSingleton(paths);
        builder.Services.AddSingleton<IAppProcessCheck, AppProcessCheck>();
        builder.Services.AddSingleton<ILibraryBackup, LibraryBackup>();
        builder.Services.AddSingleton<ILibraryAccess, LibraryAccess>();
        builder.Services.AddSingleton<ICardFields, CardFields>();
        builder.Services.AddSingleton<ICardService, CardService>();
        builder.Services.AddSingleton<IDeckService, DeckService>();
        builder.Services.AddSingleton<IDeleteConfirmations, DeleteConfirmations>();

        builder.Services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new ModelContextProtocol.Protocol.Implementation
                {
                    Name = "vocalens",
                    Version = "0.1.0"
                };
                options.ServerInstructions = ToolTexts.ServerInstructions;
            })
            .WithStdioServerTransport()
            .WithRequestFilters(filters => filters.AddCallToolFilter(InputErrorFilter.Create))
            .WithTools<CardTools>()
            .WithTools<DeckTools>();

        await builder.Build().RunAsync();
        return 0;
    }
}
