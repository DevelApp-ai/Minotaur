using System.Text.Json;
using Minotaur.Agents;
using Minotaur.Cli;
using Orlogiq.Agents;
using Xunit;

namespace Minotaur.Agents.Tests;

/// <summary>
/// Minotaur #350 parity tests: the agent exposes the 'minotaur mcp' tool surface and a
/// framework-side invoke returns the same payload as a direct MCP dispatch call.
/// minotaur.grammars is the read-only probe (no source file needed).
/// </summary>
public class MinotaurAgentParityTests
{
    [Fact]
    public void Definition_is_minotaur_with_shipped_tools_allowlisted()
    {
        var plugin = new MinotaurAgentPlugin();

        Assert.Equal("minotaur", plugin.Definition.Id);
        var tools = new MinotaurAgentTools().Tools;
        Assert.Contains(tools, t => t.Name == "minotaur.parse");
        Assert.Contains(tools, t => t.Name == "minotaur.grammars");
        foreach (var tool in tools)
            Assert.True(plugin.Definition.Permissions.IsToolAllowed(tool.Name), tool.Name);
    }

    [Fact]
    public async Task Invoke_minotaur_grammars_matches_direct_dispatch()
    {
        var plugin = new MinotaurAgentPlugin();
        var grammarsRoot = McpServerPublic.GrammarsRoot;

        var directLine = McpServerPublic.CallTool("minotaur.grammars", null, grammarsRoot);
        var viaAgent = await plugin.InvokeAsync(new AgentRequest
        {
            RunId = "test-1",
            Operation = "minotaur.grammars",
            Input = null,
            Metadata = new Dictionary<string, string> { ["wire"] = "mcp" }
        });

        Assert.Equal(AgentRunStatus.Completed, viaAgent.Status);
        Assert.NotNull(viaAgent.Output);
        using var directDoc = JsonDocument.Parse(directLine);
        var directText = directDoc.RootElement
            .GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString();
        // Same payload text as the direct 'minotaur mcp' dispatch.
        Assert.Equal(directText, viaAgent.Output!.RootElement.GetRawText());
    }

    [Fact]
    public async Task Invoke_unknown_operation_fails_closed()
    {
        var plugin = new MinotaurAgentPlugin();

        var run = await plugin.InvokeAsync(new AgentRequest
        {
            RunId = "test-2",
            Operation = "textmate.parse", // not shipped yet — must fail closed, not crash
            Input = JsonDocument.Parse("{}")
        });

        Assert.Equal(AgentRunStatus.Failed, run.Status);
        Assert.Contains("textmate.parse", run.Error ?? "");
    }

    [Fact]
    public async Task Invoke_missing_required_arg_fails_closed()
    {
        var plugin = new MinotaurAgentPlugin();

        var run = await plugin.InvokeAsync(new AgentRequest
        {
            RunId = "test-3",
            Operation = "minotaur.parse",
            Input = JsonDocument.Parse("{}") // missing grammar + src
        });

        // The dispatch returns a JSON-RPC error or an isError result — either way Failed.
        Assert.Equal(AgentRunStatus.Failed, run.Status);
    }
}
