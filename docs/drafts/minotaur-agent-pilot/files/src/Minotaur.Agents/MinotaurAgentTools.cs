using Orlogiq.Agents;

namespace Minotaur.Agents;

/// <summary>
/// The tool surface of the Minotaur agent (Minotaur #350): the MCP tools of
/// <c>minotaur mcp</c> (<see cref="Cli.McpServer"/>), exposed as one <see cref="IAgentTools"/>
/// so the Orlog Agents framework serves them over stdio (stdio://minotaur) and Streamable
/// HTTPS. Shipped tools today: minotaur.parse, minotaur.grammars. The TextMate bridge tools
/// (textmate.parse/graph/scan, #319/#327) and Labyrinth SAST tools land in the same surface
/// as they ship; unknown names fail closed at dispatch.
/// </summary>
public sealed class MinotaurAgentTools : IAgentTools
{
    /// <inheritdoc />
    public IReadOnlyList<AgentTool> Tools { get; } = new List<AgentTool>
    {
        new()
        {
            Name = "minotaur.parse",
            Description = "Parse a source file with a Minotaur-Grammars grammar and return the parse result as JSON. Generic over every downloaded grammar.",
            InputSchemaJson = """{"type":"object","properties":{"grammar":{"type":"string","description":"Grammar name or id, e.g. develapp.powerfx, develapp.dataverse, yaml, csharp10, xml"},"src":{"type":"string","description":"Path to the source file to parse"}},"required":["grammar","src"]}"""
        },
        new()
        {
            Name = "minotaur.grammars",
            Description = "List all grammar names resolvable by minotaur.parse.",
            InputSchemaJson = """{"type":"object","properties":{}}"""
        },
    };
}
