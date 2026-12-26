using System.Text.Json;
using DevelApp.StepLexer;
using DevelApp.StepParser;
using Minotaur.Labyrinth;

namespace Minotaur.Cli;

/// <summary>
/// Minimal newline-delimited JSON-RPC 2.0 server over stdio (the MCP stdio
/// transport). Started by <c>minotaur mcp</c>; speaks just enough of the MCP
/// wire protocol for <c>tools/list</c> and <c>tools/call</c> so consumers
/// like Golem's PowerFx translator plugin can parse through Minotaur without
/// referencing the parser/lexer engine directly (Minotaur#315, Golem#355
/// binding access rules).
/// </summary>
public static class McpServer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    /// <summary>Runs the stdio server loop until stdin closes.</summary>
    public static int Run()
    {
        var grammarsRoot = ScanHost.FindGrammarsRoot();
        string? line;
        while ((line = Console.In.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            string response;
            try
            {
                response = HandleLine(line, grammarsRoot);
            }
            catch (Exception ex)
            {
                response = JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["jsonrpc"] = "2.0",
                    ["id"] = null,
                    ["error"] = new Dictionary<string, object>
                    {
                        ["code"] = -32603,
                        ["message"] = ex.Message,
                    },
                }, JsonOptions);
            }

            Console.Out.WriteLine(response);
            Console.Out.Flush();
        }

        return LabyrinthExitCodes.Success;
    }

    private static string HandleLine(string line, string grammarsRoot)
    {
        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        var id = root.TryGetProperty("id", out var idEl) ? idEl : default;
        var method = root.TryGetProperty("method", out var m) ? m.GetString() : null;

        return method switch
        {
            "initialize" => WriteResult(id, new
            {
                protocolVersion = "2024-11-05",
                capabilities = new { tools = new { } },
                serverInfo = new { name = "minotaur", version = "0.2.0" },
            }),
            "notifications/initialized" => string.Empty,
            "tools/list" => WriteResult(id, new
            {
                tools = new object[]
                {
                    new
                    {
                        name = "minotaur.parse",
                        description = "Parse a source file with a Minotaur-Grammars grammar and return the parse result as JSON. Generic over every downloaded grammar (Minotaur#315).",
                        inputSchema = new
                        {
                            type = "object",
                            properties = new
                            {
                                grammar = new { type = "string", description = "Grammar name or id, e.g. develapp.powerfx, develapp.dataverse, yaml, csharp10, xml" },
                                src = new { type = "string", description = "Path to the source file to parse" },
                            },
                            required = new[] { "grammar", "src" },
                        },
                    },
                    new
                    {
                        name = "minotaur.grammars",
                        description = "List all grammar names resolvable by minotaur.parse.",
                        inputSchema = new { type = "object", properties = new { } },
                    },
                },
            }),
            "tools/call" => HandleToolCall(root, id, grammarsRoot),
            _ => WriteError(id, -32601, $"Method not found: {method}"),
        };
    }

    private static string HandleToolCall(JsonElement root, JsonElement id, string grammarsRoot)
    {
        if (!root.TryGetProperty("params", out var prms)
            || !prms.TryGetProperty("name", out var nameEl))
        {
            return WriteError(id, -32602, "tools/call requires params.name");
        }

        var toolName = nameEl.GetString();
        var args = prms.TryGetProperty("arguments", out var a) ? a : default;

        try
        {
            var payload = toolName switch
            {
                "minotaur.parse" => HandleParse(args, grammarsRoot),
                "minotaur.grammars" => HandleListGrammars(grammarsRoot),
                _ => null,
            };

            if (payload is null)
            {
                return WriteError(id, -32602, $"Unknown tool: {toolName}");
            }

            return WriteResult(id, new
            {
                content = new[]
                {
                    new { type = "text", text = JsonSerializer.Serialize(payload, JsonOptions) },
                },
            });
        }
        catch (Exception ex)
        {
            return WriteResult(id, new
            {
                content = new[]
                {
                    new { type = "text", text = JsonSerializer.Serialize(new { error = ex.Message }, JsonOptions) },
                },
                isError = true,
            });
        }
    }

    private static object HandleParse(JsonElement args, string grammarsRoot)
    {
        var grammar = args.TryGetProperty("grammar", out var g) ? g.GetString() : null;
        var src = args.TryGetProperty("src", out var s) ? s.GetString() : null;

        if (string.IsNullOrWhiteSpace(grammar))
        {
            throw new ArgumentException("Missing required argument 'grammar'.");
        }

        if (string.IsNullOrWhiteSpace(src))
        {
            throw new ArgumentException("Missing required argument 'src'.");
        }

        if (!File.Exists(src))
        {
            throw new FileNotFoundException($"Source file not found: {src}");
        }

        var grammarPath = GrammarResolver.ResolvePath(grammarsRoot, grammar);
        var grammarContent = File.ReadAllText(grammarPath);
        var source = File.ReadAllText(src);

        using var engine = new StepParserEngine();
        engine.LoadGrammarFromContent(grammarContent, Path.GetFileName(grammarPath));
        var result = engine.Parse(source, src);

        return new
        {
            success = result.Success,
            grammar,
            grammarPath = Path.GetRelativePath(grammarsRoot, grammarPath).Replace(Path.DirectorySeparatorChar, '/'),
            sourcePath = src,
            parseTimeMs = result.ParseTime.TotalMilliseconds,
            pathCount = result.PathCount,
            tokens = result.ResolvedTokens.Count > 0
                ? result.ResolvedTokens.Select(ToTokenJson).ToArray()
                : result.Tokens.Select(ToTokenJson).ToArray(),
            errors = result.Errors,
            diagnostics = result.Diagnostics.Select(d => new
            {
                code = d.Code,
                severity = d.Severity.ToString(),
                message = d.Message,
                line = d.Line,
                column = d.Column,
                position = d.Position,
            }).ToArray(),
        };
    }

    private static object HandleListGrammars(string grammarsRoot) => new
    {
        grammars = GrammarResolver.ListAvailable(grammarsRoot),
    };

    private static object ToTokenJson(StepToken token)
    {
        var location = token.Location;
        return new
        {
            type = token.Type,
            value = token.Value,
            startPosition = token.StartPosition,
            length = token.Length,
            line = location?.StartLine ?? 0,
            column = location?.StartColumn ?? 0,
            endLine = location?.EndLine ?? 0,
            endColumn = location?.EndColumn ?? 0,
        };
    }

    private static string WriteResult(JsonElement id, object result) =>
        JsonSerializer.Serialize(new { jsonrpc = "2.0", id, result }, JsonOptions);

    private static string WriteError(JsonElement id, int code, string message) =>
        JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id,
            error = new { code, message },
        }, JsonOptions);
}
