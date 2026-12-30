using Minotaur.Agents;
using Orlogiq.Agents.Mcp;

// Minotaur agent host (Minotaur #350): serves the 'minotaur mcp' tool surface through the
// Orlog Agents framework, addressable as stdio://minotaur (and https://… with --http).
// Usage:
//   minotaur-agent [--grammars-root <dir>]              # stdio MCP (default)
//   minotaur-agent [--grammars-root <dir>] --http 8080  # Streamable HTTP MCP (loopback default)
var grammarsRoot = ResolveArg(args, "--grammars-root");
var httpPort = ResolveArg(args, "--http");

var plugin = new MinotaurAgentPlugin(grammarsRoot);
var tools = new MinotaurAgentTools();

if (httpPort is not null)
{
    if (!int.TryParse(httpPort, out var port) || port <= 0)
    {
        Console.Error.WriteLine("--http requires a positive port");
        return 2;
    }
    var config = new McpHttpConfig { BindAddress = "127.0.0.1", Port = port };
    await using var server = McpServers.CreateHttp(plugin, tools, config);
    await server.StartAsync();
    Console.Error.WriteLine($"minotaur-agent: Streamable HTTP MCP on {server.BoundPrefix}");
    await Task.Delay(Timeout.Infinite);
    return 0;
}

var stdio = McpServers.CreateStdio(plugin, tools);
Console.Error.WriteLine("minotaur-agent: stdio MCP");
await stdio.RunAsync(Console.In, Console.Out);
return 0;

static string? ResolveArg(string[] args, string name)
{
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (string.Equals(args[i], name, StringComparison.Ordinal))
            return args[i + 1];
    }
    return null;
}
