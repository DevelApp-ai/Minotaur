using System.Text.Json;
using Minotaur.Labyrinth;

namespace Minotaur.Cli;

/// <summary>
/// Public entry into the existing MCP stdio dispatch (Minotaur #350 carrier): lets the
/// Minotaur.Agents pilot plugin drive <c>tools/call</c> in-proc instead of spawning
/// <c>minotaur mcp</c>, so the framework surface is byte-identical to <c>minotaur mcp</c>.
/// New file; the only existing-file change is the one-word visibility patch
/// (patches/mcpserver-visibility.patch) making McpServer.HandleLine internal.
/// </summary>
public static class McpServerPublic
{
    /// <summary>Grammars root used by the CLI MCP server.</summary>
    public static string GrammarsRoot => ScanHost.FindGrammarsRoot();

    /// <summary>Run one JSON-RPC line through the MCP dispatch; returns the response line.</summary>
    public static string HandleLinePublic(string line, string grammarsRoot) =>
        McpServer.HandleLine(line, grammarsRoot);

    /// <summary>
    /// Call one MCP tool by name with a JSON arguments object; returns the raw JSON-RPC
    /// response line (result.content[0].text carries the tool payload, or error).
    /// </summary>
    public static string CallTool(string toolName, string? argumentsJson, string grammarsRoot)
    {
        var request = new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "tools/call",
            @params = new
            {
                name = toolName,
                arguments = argumentsJson is null ? null : JsonSerializer.Deserialize<JsonElement>(argumentsJson)
            }
        };
        return HandleLinePublic(JsonSerializer.Serialize(request), grammarsRoot);
    }
}
