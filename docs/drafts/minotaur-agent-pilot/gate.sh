#!/usr/bin/env bash
# Minotaur #350 (Minotaur.Agents) pre-push gate — run on a Z13 with the .NET 8 SDK and
# network access. Enforces the org rule: never push unverified C#.
#
# Flow:
#   1. Pre-check: the Orlogiq package pinned in files/src/Minotaur.Agents/Minotaur.Agents.csproj
#      must expose the Orlogiq.Agents namespace (OA0+OA1+OA2 merged on Orlogiq main and the
#      NuGet published). Verified by a tiny compile probe.
#   2. Baseline: build src/Minotaur.sln (Debug) + run tests/Minotaur.Tests, record failures.
#   3. Materialize files/** and apply patches/mcpserver-visibility.patch.
#   4. Build + test with the changes.
#   5. Build OK and no NEW failures vs baseline => branch feat/minotaur-agent-pilot, drop the
#      carrier dir, commit, push, open the PR with pr-body.md.
#   6. Any failure: stop, leave the tree materialized, report — do NOT push.
#
# Usage:  bash docs/drafts/minotaur-agent-pilot/gate.sh [--source <nuget-source>] [--skip-grammar-download]
set -euo pipefail

CARRIER_DIR="docs/drafts/minotaur-agent-pilot"
BRANCH="feat/minotaur-agent-pilot"
NUGET_SOURCE=""
SKIP_GRAMMAR_DOWNLOAD=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --source) NUGET_SOURCE="${2:?missing nuget source}"; shift 2;;
    --skip-grammar-download) SKIP_GRAMMAR_DOWNLOAD="-p:SkipGrammarDownload=true"; shift;;
    *) echo "unknown arg: $1"; exit 1;;
  esac
done

restore_source_args=()
if [[ -n "$NUGET_SOURCE" ]]; then restore_source_args=(--source "$NUGET_SOURCE"); fi

count_failed() {
  local log="$1" rc="$2" n
  n=$(grep -cE '^  Failed [A-Za-z0-9_]' "$log" 2>/dev/null || true)
  if [[ "$n" -eq 0 ]]; then
    n=$(grep -oE 'Failed: *[0-9]+' "$log" 2>/dev/null | grep -oE '[0-9]+' | awk '{s+=$1} END {print s+0}')
  fi
  if [[ "$rc" -ne 0 && "$n" -eq 0 ]]; then n=999; fi
  echo "$n"
}

echo "== [0/5] pre-check: Orlogiq package carries Orlogiq.Agents =="
git fetch origin main
git checkout main
git pull --ff-only origin main
git status --porcelain
PROBE_DIR=$(mktemp -d)
cat > "$PROBE_DIR/probe.csproj" <<'PROBE'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Orlogiq" Version="1.4.0" />
  </ItemGroup>
</Project>
PROBE
cat > "$PROBE_DIR/Probe.cs" <<'PROBE'
namespace Probe;
public static class Probe
{
    public static System.Type[] Types => new[]
    {
        typeof(Orlogiq.Agents.IAgentPlugin),
        typeof(Orlogiq.Agents.IAgentTools),
        typeof(Orlogiq.Agents.Mcp.McpServers)
    };
}
PROBE
if ! dotnet build "$PROBE_DIR/probe.csproj" -c Debug "${restore_source_args[@]}" > /tmp/minotaur-agent-probe.log 2>&1; then
  echo "== Orlogiq 1.4.0 does not carry Orlogiq.Agents — merge Orlogiq OA0/OA1/OA2 real PRs and publish the NuGet first =="
  tail -20 /tmp/minotaur-agent-probe.log
  exit 1
fi
rm -rf "$PROBE_DIR"

echo "== [1/5] baseline build+test on clean main =="
dotnet restore src/Minotaur.sln "${restore_source_args[@]}"
dotnet build src/Minotaur.sln -c Debug --no-restore $SKIP_GRAMMAR_DOWNLOAD 2>&1 | tee /tmp/minotaur-agent-baseline-build.log
set +e
dotnet test tests/Minotaur.Tests/Minotaur.Tests.csproj -c Debug --no-restore $SKIP_GRAMMAR_DOWNLOAD 2>&1 | tee /tmp/minotaur-agent-baseline-test.log
BASE_TEST_RC=${PIPESTATUS[0]}
set -e
BASELINE_FAILURES=$(count_failed /tmp/minotaur-agent-baseline-test.log "$BASE_TEST_RC")
echo "baseline failed tests: $BASELINE_FAILURES"

echo "== [2/5] materialize carrier files + visibility patch =="
cp -r "$CARRIER_DIR/files/." .
git apply "$CARRIER_DIR/patches/mcpserver-visibility.patch"
echo "materialized:"; git status --porcelain

echo "== [3/5] build + test with the agent plugin =="
dotnet restore src/Minotaur.sln "${restore_source_args[@]}"
dotnet build src/Minotaur.sln -c Debug --no-restore $SKIP_GRAMMAR_DOWNLOAD 2>&1 | tee /tmp/minotaur-agent-build.log
dotnet build src/Minotaur.Agents/Minotaur.Agents.csproj -c Debug $SKIP_GRAMMAR_DOWNLOAD 2>&1 | tee -a /tmp/minotaur-agent-build.log
set +e
dotnet test tests/Minotaur.Agents.Tests/Minotaur.Agents.Tests.csproj -c Debug $SKIP_GRAMMAR_DOWNLOAD --logger "trx;LogFileName=agent.trx" 2>&1 | tee /tmp/minotaur-agent-test.log
dotnet test tests/Minotaur.Tests/Minotaur.Tests.csproj -c Debug --no-restore $SKIP_GRAMMAR_DOWNLOAD 2>&1 | tee /tmp/minotaur-agent-regress-test.log
TEST_RC=${PIPESTATUS[0]}
set -e
NEW_FAILURES=$(count_failed /tmp/minotaur-agent-test.log "$TEST_RC")
REGRESS_FAILURES=$(count_failed /tmp/minotaur-agent-regress-test.log 0)
echo "agent tests failed: $NEW_FAILURES / regression failed: $REGRESS_FAILURES (baseline $BASELINE_FAILURES)"

if ! grep -q "Build succeeded" /tmp/minotaur-agent-build.log; then
  echo "== BUILD FAILED — not pushing =="; exit 1
fi
if [[ "$NEW_FAILURES" -gt 0 || "$REGRESS_FAILURES" -gt "$BASELINE_FAILURES" ]]; then
  echo "== NEW TEST FAILURES — not pushing =="; exit 1
fi
echo "== gate green: build OK, no new failures =="

echo "== [4/5] branch, drop carrier dir, revert patch file, commit, push =="
cp "$CARRIER_DIR/pr-body.md" /tmp/minotaur-agent-pr-body.md
git checkout -b "$BRANCH"
git rm -r --quiet "$CARRIER_DIR"
git add -A
git commit -m "Minotaur.Agents (#350): IAgentPlugin + IAgentTools over the 'minotaur mcp' surface

- src/Minotaur.Cli/McpServerPublic.cs (new): public wrapper over the MCP JSON-RPC
  dispatch (CallTool/HandleLinePublic/GrammarsRoot)
- src/Minotaur.Cli/McpServer.cs: HandleLine private -> internal (one word) so the plugin
  assembly can drive the existing dispatch
- src/Minotaur.Agents/: MinotaurAgentPlugin (id 'minotaur', in-proc dispatch, byte-identical
  to 'minotaur mcp'), MinotaurAgentTools (minotaur.parse, minotaur.grammars; textmate.* and
  labyrinth.* join as they ship), minotaur-agent host (stdio://minotaur default, --http via
  framework McpServers), csproj pinning the Orlogiq NuGet (Orlogiq.Agents)
- tests/Minotaur.Agents.Tests: parity (definition/allowlist, invoke vs direct dispatch
  payload equality, fail-closed unknown op / missing arg)"
git push -u origin "$BRANCH"

echo "== [5/5] open PR =="
gh pr create --base main --head "$BRANCH" --title "Minotaur.Agents: IAgentPlugin + IAgentTools over the 'minotaur mcp' surface (Minotaur #350)" --body-file /tmp/minotaur-agent-pr-body.md 2>/dev/null \
  || { echo "gh CLI unavailable; create the PR manually: base=main head=$BRANCH, body at /tmp/minotaur-agent-pr-body.md"; }

echo "== DONE =="
