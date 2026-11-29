# Reference measurement environment (Track GSE L3, issue #246 / #252)

Reference run: GitHub Actions `CI/CD Pipeline` run
[46163609928](https://github.com/DevelApp-ai/Minotaur/actions/runs/46163609928)
on commit `2c35f0fb19ae0ddfd45d70a719e5d7f2652c9043` (main).

- Runner: `ubuntu-latest` (GitHub-hosted, 4 logical processors)
- OS: Ubuntu 26.04.1 LTS
- Runtime: .NET 8.0.34 (X64)
- Harness: `src/Minotaur.Benchmarks.Labyrinth` at `--pairs 10 --reps 3`
  (committed reference scale; detection + timing + per-rule attribution)
- Artifacts: `article-measurements-issue-246` (full run) and
  `article-measurements-issue-246-surface` (fast compile-time surface report)

The committed `results.json` / `RESULTS.md` / `ground-truth.json` are the
exact files that run produced; the corpus is deterministic (no seed), so
`--corpus-only` regenerates `ground-truth.json` byte-identically anywhere.
