using System.Text.Json;
using Minotaur.Cli;
using Orlogiq.Agents;

namespace Minotaur.Agents;

/// <summary>
/// The Minotaur Orlog Agent (Minotaur #350; Orlogiq #162 framework). Implements
/// <see cref="IAgentPlugin"/> by driving the existing <c>minotaur mcp</c> JSON-RPC dispatch
/// in-proc (<see cref="McpServerPublic"/>), so a call through the framework's MCP surface
/// (stdio://minotaur) returns byte-identical payloads to <c>minotaur mcp</c>.
/// </summary>
public sealed class MinotaurAgentPlugin : IAgentPlugin
{
    private readonly string _grammarsRoot;

    /// <summary>Create the plugin; grammars root defaults to the CLI resolver.</summary>
    public MinotaurAgentPlugin(string? grammarsRoot = null)
    {
        _grammarsRoot = grammarsRoot ?? McpServerPublic.GrammarsRoot;
        Definition = new AgentDefinition
        {
            Id = "minotaur",
            Version = "1.0.0",
            Name = "Minotaur",
            Description = "Minotaur agent: grammar parse surface (minotaur.parse, minotaur.grammars); TextMate bridge and Labyrinth tools join as they ship.",
            Capabilities = new MinotaurAgentTools().Tools
                .Select(t => new AgentCapability { Name = t.Name, Kind = CapabilityKind.McpTool, Description = t.Description, InputSchemaJson = t.InputSchemaJson })
                .ToList(),
            // Pilot posture: all shipped tools allowlisted; hosts tighten per deployment.
            Permissions = new AgentPermissions
            {
                AllowedTools = new HashSet<string>(
                    new MinotaurAgentTools().Tools.Select(t => t.Name), StringComparer.Ordinal)
            }
        };
    }

    /// <inheritdoc />
    public AgentDefinition Definition { get; }

    /// <inheritdoc />
    public Task<AgentRun> InvokeAsync(AgentRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var started = DateTimeOffset.UtcNow;
        try
        {
            var argsJson = request.Input?.RootElement.GetRawText();
            var responseLine = McpServerPublic.CallTool(request.Operation, argsJson, _grammarsRoot);
            using var response = JsonDocument.Parse(responseLine);
            var root = response.RootElement;

            if (root.TryGetProperty("error", out var errorEl))
            {
                return Task.FromResult(new AgentRun
                {
                    RunId = request.RunId,
                    Status = AgentRunStatus.Failed,
                    Error = errorEl.TryGetProperty("message", out var msg) ? msg.GetString() : "tool call failed",
                    StartedUtc = started,
                    CompletedUtc = DateTimeOffset.UtcNow
                });
            }

            var text = root.TryGetProperty("result", out var resultEl)
                && resultEl.TryGetProperty("content", out var contentEl)
                && contentEl.GetArrayLength() > 0
                && contentEl[0].TryGetProperty("text", out var textEl)
                    ? textEl.GetString()
                    : "{}";
            var isError = resultEl.TryGetProperty("isError", out var ie) && ie.GetBoolean();

            return Task.FromResult(new AgentRun
            {
                RunId = request.RunId,
                Status = isError ? AgentRunStatus.Failed : AgentRunStatus.Completed,
                Output = JsonDocument.Parse(text ?? "{}"),
                Error = isError ? text : null,
                StartedUtc = started,
                CompletedUtc = DateTimeOffset.UtcNow
            });
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Task.FromResult(new AgentRun
            {
                RunId = request.RunId,
                Status = AgentRunStatus.Failed,
                Error = ex.Message,
                StartedUtc = started,
                CompletedUtc = DateTimeOffset.UtcNow
            });
        }
    }
}
