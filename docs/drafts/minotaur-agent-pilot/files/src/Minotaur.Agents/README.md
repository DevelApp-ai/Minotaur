# Minotaur.Agents — Minotaur Orlog Agent (#350)

Makes Minotaur an Orlog Agent (Orlogiq `Orlogiq.Agents` framework, tracker Orlogiq #162): the
`minotaur mcp` tool surface served through the framework's MCP transports, addressable as
`stdio://minotaur` (stdio spawn) or `https://…` (`--http`).

- `MinotaurAgentPlugin.cs` — `IAgentPlugin` id `minotaur`; `InvokeAsync` drives the `minotaur mcp`
  JSON-RPC dispatch in-proc via `McpServerPublic` (byte-identical payloads).
- `MinotaurAgentTools.cs` — `IAgentTools`: `minotaur.parse`, `minotaur.grammars` today;
  `textmate.parse/graph/scan` (#319/#327) and Labyrinth SAST tools join as they ship.
- `Program.cs` — `minotaur-agent [--grammars-root <dir>] [--http <port>]` host over the
  framework `McpServers`.

Deny-by-default permissions (shipped tools allowlisted for the pilot). No raw latents/weights
over any wire; no automatic learning over MCP/A2A traffic.

Complementary: Orlogiq #221 (OA7) lets other agents consume `minotaur mcp` tools via an MCP
client proxy without addressing Minotaur as an agent.
