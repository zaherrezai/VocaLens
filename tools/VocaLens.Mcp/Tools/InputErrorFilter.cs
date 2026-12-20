using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace VocaLens.Mcp.Tools;

/// <summary>
/// Turns "the arguments do not fit" errors (for example an unknown field name) into a clear message.
/// Without it the AI app only sees "An error occurred" and cannot correct its request.
/// </summary>
internal static class InputErrorFilter
{
    /// <summary>Wraps the next step of the tool call pipeline.</summary>
    internal static McpRequestHandler<CallToolRequestParams, CallToolResult> Create(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next)
    {
        return async (context, cancellationToken) =>
        {
            try
            {
                return await next(context, cancellationToken);
            }
            catch (JsonException ex)
            {
                throw new McpException("The arguments do not match the tool's input schema: " + ex.Message +
                    " Unknown field names are not allowed; check the spelling against the schema.");
            }
            catch (ArgumentException ex) when (ex is not ArgumentNullException)
            {
                throw new McpException("Invalid argument: " + ex.Message);
            }
        };
    }
}
