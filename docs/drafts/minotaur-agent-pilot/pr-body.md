## Summary

- Adds `src/Minotaur.Agents`: the Minotaur Orlog Agent (Minotaur #350, companion to the Golem #422 pilot). `MinotaurAgentPlugin : IAgentPlugin` (id `minotaur`) drives the existing `minotaur mcp` JSON-RPC dispatch in-proc via a new public wrapper (`McpServerPublic`), so framework MCP calls (`stdio://minotaur`, `--http`) are byte-identical to `minotaur mcp`. One-word patch: `McpServer.HandleLine` becomes `internal`.
- `MinotaurAgentTools : IAgentTools`: shipped tools `minotaur.parse`, `minotaur.grammars`; `textmate.*` (TextMate bridge #319/#327) and Labyrinth SAST tools join the same surface as they ship (unknown names fail closed).
- `minotaur-agent` host binary: stdio default / `--http <port>` via the framework `McpServers`; deny-by-default permissions with shipped tools allowlisted.
- Parity tests: definition/allowlist, invoke vs direct dispatch payload equality, fail-closed unknown op / missing arg.
- Depends on the Orlogiq NuGet carrying `Orlogiq.Agents` (Orlogiq #179/#174/#172, proposed v1.4.0 line).

## Verification

- `bash docs/drafts/minotaur-agent-pilot/gate.sh` on a Z13 (baseline build+test, materialize + visibility patch, build+test, no-new-failures comparison). Grammar download needs network or `-p:SkipGrammarDownload=true`.
- `tests/Minotaur.Agents.Tests`: 4 parity tests.
