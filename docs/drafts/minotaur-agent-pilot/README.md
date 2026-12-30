# Minotaur agent carrier — Minotaur.Agents (#350)

Staged changeset for Minotaur #350 (Minotaur as an Orlog Agent, companion to the Golem #422
pilot), following the org carrier pattern: this sandbox has no .NET SDK and no outbound
network, so the mandatory pre-push build+test gate cannot run here. `docs/**` is excluded
from compilation.

## Layout

- `files/` — the payload, mirroring repo paths. New files only, EXCEPT one anchored one-word
  patch: `patches/mcpserver-visibility.patch` changes `McpServer.HandleLine` from `private` to
  `internal` so the new plugin assembly can drive the existing dispatch. gate.sh applies it.
- `patches/mcpserver-visibility.patch` — the one-word visibility change (anchored).
- `gate.sh` — run on a Z13 with the .NET 8 SDK and network: baseline build+test on clean
  main, materialize `files/`, apply the patch, build+test, compare failures, then branch
  `feat/minotaur-agent-pilot`, drop the carrier dir, push, open the real PR with pr-body.md.
- `pr-body.md` — body for the real PR (no closing keywords; #350 closes via a closing
  comment naming the PR after merge).

## What it adds

- `src/Minotaur.Cli/McpServerPublic.cs` (new) — public wrapper over the `minotaur mcp`
  JSON-RPC dispatch (`CallTool`, `HandleLinePublic`, `GrammarsRoot`).
- `src/Minotaur.Agents/` — the Minotaur Orlog Agent: `MinotaurAgentPlugin : IAgentPlugin`
  (id `minotaur`) driving the MCP dispatch in-proc (byte-identical to `minotaur mcp`),
  `MinotaurAgentTools : IAgentTools` (shipped tools `minotaur.parse`, `minotaur.grammars`;
  `textmate.*`/`labyrinth.*` join as they ship), `minotaur-agent` host (stdio://minotaur
  default, `--http <port>`), csproj pinning the Orlogiq NuGet (Orlogiq.Agents).
- `tests/Minotaur.Agents.Tests` — parity: definition/allowlist, invoke vs direct dispatch
  payload equality, fail-closed unknown op / missing arg.

## Dependencies

gate.sh fails loud unless the Orlogiq NuGet pinned in `Minotaur.Agents.csproj` carries
`Orlogiq.Agents` (Orlogiq OA0 #179 + OA1 #174 + OA2 #172 merged + published; proposed v1.4.0).
Note: Minotaur.Cli downloads grammars at build time — run gate.sh with network, or pass
`-p:SkipGrammarDownload=true` for a compile-only pass.
