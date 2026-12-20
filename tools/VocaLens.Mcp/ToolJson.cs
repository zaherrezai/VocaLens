using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VocaLens.Mcp;

/// <summary>The JSON format of every tool answer: camelCase names, no null values, readable Persian text.</summary>
internal static class ToolJson
{
    /// <summary>Shared serializer settings for tool answers.</summary>
    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Keeps Persian and German letters as they are instead of \u escapes (shorter and readable).
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Turns a tool answer into JSON text.</summary>
    internal static string Serialize(object value)
    {
        return JsonSerializer.Serialize(value, Options);
    }
}
