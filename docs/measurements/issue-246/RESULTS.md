# Labyrinth csharp10 Rule Pack Measurement (Minotaur #246, Track GSE L3)

Minotaur commit: `2c35f0fb19ae0ddfd45d70a719e5d7f2652c9043`

## Protocol

Each generated program is parsed once per repetition (grammar `csharp10`, the
same `ScanHost.BuildGraph` path as `minotaur labyrinth scan`, which resolves and
compiles the grammar once per file), then the full shipped rule pack runs over
the graph (`ScanHost.RunRules`). Detection compares the last repetition's
findings against the exact ground truth (rule id, file, 1-based sink line)
built into the corpus. Per-rule attribution compiles each rule alone and runs
it over that rule's own programs (parse included). Reported timings are
medians over all 3 repetitions and 100 files.

## Environment

- OS: Ubuntu 26.04.1 LTS
- Runtime: .NET 8.0.34 (X64)
- Logical processors: 4

## Corpus

- Rules: 5
- Programs per rule: 20 (10 vulnerable + 10 safe)
- Programs total: 100
- Lines total: 1595
- Expected findings: 50

## Detection vs ground truth

| Rule | Expected | TP | FN | FP | Detection rate |
| --- | ---: | ---: | ---: | ---: | ---: |
| `csharp-null-deref-unguarded-maybe-null` | 10 | 10 | 0 | 0 | 100% |
| `csharp-unsafe-as-cast-deref` | 10 | 10 | 0 | 0 | 100% |
| `csharp-array-index-unvalidated-input` | 10 | 10 | 0 | 0 | 100% |
| `csharp-divide-by-constant-zero` | 10 | 10 | 0 | 0 | 100% |
| `csharp-modulo-by-constant-zero` | 10 | 10 | 0 | 0 | 100% |

**Overall**: TP 50, FN 0, FP 0, detection rate 100%, precision 100%.

## Timing

Per-file medians (grammar load and rule compilation included, as the shipped
scan path performs them):

| Phase | ms/file (median) |
| --- | ---: |
| Parse (`ScanHost.BuildGraph`) | 18.002 |
| Full pack (`ScanHost.RunRules`, 5 rules) | 0.053 |

Single-rule attribution (rule compiled alone, run over that rule's programs,
parse included), ms/file:

| Rule | ms/file |
| --- | ---: |
| `csharp-null-deref-unguarded-maybe-null` | 24.341 |
| `csharp-unsafe-as-cast-deref` | 24.393 |
| `csharp-array-index-unvalidated-input` | 24.812 |
| `csharp-divide-by-constant-zero` | 24.770 |
| `csharp-modulo-by-constant-zero` | 25.355 |

Wall clock for 3 full repetitions over 100 programs: 9185.2 ms.
Managed allocation across those repetitions: 9150212424 bytes.

## Rule-language surface (engine-side, LAB harness #263)

Features used by the pack: `sanitizers`, `search-pattern`, `sinks`, `sources`, `taint`.

| Rule | Type | Entries | Patterns | Metavars | Delegates | Compile ms | Features |
| --- | --- | ---: | ---: | ---: | ---: | ---: | --- |
| `csharp-array-index-unvalidated-input` | taint | 3 | 3 | 2 | 3 | 75.599 | `sanitizers`, `sinks`, `sources`, `taint` |
| `csharp-divide-by-constant-zero` | search | 1 | 1 | 1 | 1 | 1.365 | `search-pattern` |
| `csharp-modulo-by-constant-zero` | search | 1 | 1 | 1 | 1 | 0.642 | `search-pattern` |
| `csharp-null-deref-unguarded-maybe-null` | taint | 10 | 10 | 3 | 10 | 18.889 | `sanitizers`, `sinks`, `sources`, `taint` |
| `csharp-unsafe-as-cast-deref` | taint | 8 | 8 | 4 | 8 | 32.149 | `sanitizers`, `sinks`, `sources`, `taint` |

Pack totals: 23 patterns, 23 compiled delegates, 128.644 ms compile time. Full detail in `surface-report.json`.
