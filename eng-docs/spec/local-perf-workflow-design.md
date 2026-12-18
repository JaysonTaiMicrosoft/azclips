# Local performance workflow design

Status: implemented.

## Goal

Give developers a quick local loop for client-overhead performance:

**benchmark a build → make changes → benchmark another build → compare the saved results.**

Any single saved run can also be opened as its own report.

The workflow reuses the existing BenchmarkDotNet host, harness, fixtures, and isolation in
`tests\Benchmark`. It adds no new measurement engine. Benchmarks keep measuring client
overhead only: the existing cached-authentication, stubbed-HTTP, warm-process, and
timing-boundary behavior (see [How benchmarks work](benchmark-workflows.md)) is unchanged.

Out of scope:

- Startup benchmarks (`--product STARTUP`). Only CLI and PowerShell command benchmarks are
  covered; startup may later become another `-Platform` value.
- Telemetry trace comparison and stage breakdowns. The report compares end-to-end timings
  only; with short local runs there are too few samples for useful trace trees.
- CI, PR benchmarking, and dashboards. None of them change.

## Command line

`tools\Perf\perf.ps1` exposes exactly three commands:

```powershell
.\tools\Perf\perf.ps1 run <name> [-Ref <main|sha>] [-Platform CLI|PS] [-Extension <extension>] [-Benchmark <selector>] [-WarmupCount <n>] [-IterationCount <n>]
.\tools\Perf\perf.ps1 compare <before> <after>
.\tools\Perf\perf.ps1 open <name>
```

There are no `baseline`, `save`, or `list` commands and no `-Profile` parameter. `compare`
and `open` have no selection filters and no `-Open` switch; both always open their report.
`run` does not create a report. A "baseline" is just the run passed as `compare`'s first
argument.

Examples:

```powershell
.\tools\Perf\perf.ps1 run before -Ref main
.\tools\Perf\perf.ps1 run after -Platform CLI -Extension Resources -Benchmark ListResourceGroups
.\tools\Perf\perf.ps1 compare before after
.\tools\Perf\perf.ps1 open after
```

### Measurement counts and threshold

| Setting | Location | Default |
| --- | --- | --- |
| Warmup count | `run -WarmupCount` | Each class's `[MeasurementCounts]` (5000 for most) |
| Iteration (measurement) count | `run -IterationCount` | Each class's `[MeasurementCounts]` (5000 for most) |
| Regression/improvement threshold | compare tool (constant) | 15% |

Without either count, `perf.ps1` passes no count options and the host keeps each class's own
counts. Given either, both are passed and apply to every class; an omitted one is 5000. Both must
be at least 1. `compare` and `open` reject them. When either given count is below 5000, `run` ends
with a warning that local results are subject to noise and should be treated as rough observations
rather than evidence of a regression or improvement.

## Components

```mermaid
flowchart LR
  P["tools\Perf\perf.ps1<br/>run / compare / open"] -->|git fetch, worktree, Release build| S["Source checkout<br/>(working tree or temp worktree)"]
  P -->|"--list-cases, then run with filters + counts"| H["tests\Benchmark host<br/>(from that source)"]
  H -->|"BenchmarkDotNet JSON exports + logs"| P
  P -->|"normalize: cases + exports + context"| T["tools\Perf\Azclips.Perf.Tool<br/>(C#, no product refs)"]
  T -->|run.json| R["artifacts\Benchmark\local\runs\&lt;name&gt;\"]
  P -->|"compare before after / open name"| T
  T -->|HTML| Rep["artifacts\Benchmark\local\reports\"]
```

| Unit | Responsibility |
| --- | --- |
| `tools\Perf\perf.ps1` | The only user entry point. Resolves the source, manages the temporary worktree, builds Release, invokes the host and the tool, publishes runs atomically, and opens reports. Contains no measurement or report logic. |
| `tests\Benchmark` host | Gains the flags in [Host changes](#host-changes). It still measures; it does not write the run format. Its `ChartGenerator` is removed, so it produces no HTML or summary JSON of its own: only BenchmarkDotNet's exports and sampled telemetry. |
| `tools\Perf\Azclips.Perf.Tool` | C# console app with no product references, so it builds in seconds. Internal verbs: `normalize` (case list + BenchmarkDotNet exports + run context → `run.json`), `compare` (two runs → HTML report), and `report` (one run → HTML report). It always runs from the invoking checkout, including for `-Ref` runs. It is the only report generator. |
| `tools\Perf\Azclips.Perf.Tool.Tests` | xUnit tests for normalization, comparison, and both reports. In `azclips.slnx` the tool is under `/tools/Perf/` and its test project is in the `/tests/` folder, following `tools\Help`. |

Results come from BenchmarkDotNet's own exports (post-processing), not from a run file
written by the host. The expected case list still comes from the host before execution,
so "selected but failed" stays distinguishable from "not selected".

### Host changes

`tests\Benchmark\Program.cs` gains:

| Flag | Behavior |
| --- | --- |
| `--benchmark <selector>` | Restricts to one benchmark method. The selector is a method name (`ListResourceGroups`) or `Class.Method` (`ResourceGroupBenchmarks.ListResourceGroups`), matched case-insensitively and exactly. Combined with `--product` and `--extension` as an intersection. |
| `--warmup-count <n>`, `--iteration-count <n>` | Override the measurement counts. |
| `--list-cases <file>` | Writes the resolved expected cases as JSON (see [Case list](#case-list)) and exits without running benchmarks. An invalid or empty selection exits non-zero with a message listing valid values. |
| `--artifacts <dir>` | Writes BenchmarkDotNet output to a fixed directory instead of `artifacts\Benchmark\<timestamp>`. |

BenchmarkDotNet applies class attributes after config job mutators, so `[WarmupCount]` and
`[IterationCount]` would always beat a runner override. They are replaced by a repo-owned
`[MeasurementCounts(warmup, iterations)]` attribute that the runner reads per class: 5,000/5,000 on
`CLIBenchmarkBase` and `PSBenchmarkBase`, and 1,000/1,000 on both `FederatedIdentityCredentialBenchmarks`
classes, as before. An override replaces them. Startup classes have no such attribute and keep their
own `[SimpleJob]` settings.

Any revision whose host lacks `--list-cases` is too old for this workflow.

#### Case list

`--list-cases` builds cases with BenchmarkDotNet's converter, so each case carries its
resolved job settings:

```json
{
  "schemaVersion": 1,
  "cases": [
    {
      "id": "CLI/Resources/ResourceGroupBenchmarks.ListResourceGroups",
      "platform": "CLI",
      "extension": "Resources",
      "class": "ResourceGroupBenchmarks",
      "method": "ListResourceGroups",
      "parameters": {},
      "displayName": "CLI: List RG",
      "fullName": "Benchmark.CLI.ResourceGroupBenchmarks.ListResourceGroups",
      "settings": { "warmupCount": 10, "iterationCount": 10, "invocationCount": 1, "unrollFactor": 1, "outlierMode": "RemoveAll" }
    }
  ]
}
```

## `run` flow

1. **Validate arguments.** `<name>` may contain only letters, digits, `-`, `_`, and `.`.
   `-Platform` must be `CLI` or `PS`.
2. **Resolve the source.**
   - No `-Ref`: the invoking checkout, including uncommitted changes. Record `HEAD` and a
     dirty identity: SHA-256 over `git diff --binary HEAD` plus the paths and contents of
     untracked, non-ignored files, and the list of changed paths.
   - `-Ref main`: `git fetch origin main`, then the exact SHA of `origin/main`.
   - `-Ref <sha>`: `git rev-parse --verify <sha>^{commit}`.
   - For `-Ref`, remove any stale `%TEMP%\azclips-perf\<sha8>`, then
     `git worktree add --detach` it there. The invoking checkout is never switched or modified.
   - Check that the source's host supports `--list-cases` before building, so a too-old ref
     fails in seconds.
3. **Build Release** in the source checkout with
   `dotnet build azclips.slnx -c Release -p:CopilotSkipCliDownload=true` (the CI command).
   All logs, including `build.log`, are written from the start into
   `runs\.<name>.partial\logs\`, so they survive a failed run.
4. **Resolve cases.** Run the host with `--list-cases` and the filters.
   `perf.ps1` also passes `--list` alongside `--list-cases`: a host that predates
   `--list-cases` ignores unknown flags, so `--list` makes it list classes and exit rather than
   run the full suite.
5. **Measure.** Run the host with the same filters, the count constants, and `--artifacts`.
   Record its exit code; a non-zero exit does not stop the flow.
6. **Normalize.** `Azclips.Perf.Tool normalize` matches each expected case to an export
   entry by BenchmarkDotNet `FullName` (which includes parameter values) and writes `run.json`.
   Nothing is copied: the host's `--artifacts` output, including sampled telemetry, already
   lands in the run's `bdn\` directory.
7. **Publish atomically.** Write `runs\.<name>.partial`, then swap it in for `runs\<name>`,
   replacing an existing run of that name only now.
8. **Clean up.** Remove the `-Ref` worktree if every step succeeded; otherwise keep it and
   print its path. The next run of that SHA removes it first.
9. **Summarize.** Print expected, succeeded, and failed counts and the run path. Exit `0`
   only if every expected case succeeded. If the host exited non-zero although every case
   succeeded, print a warning with the host log path.

## Storage

```text
artifacts\Benchmark\local\
  runs\<name>\
    run.json
    cases.json  the host's expected case list
    context.json  what perf.ps1 recorded before normalization
    bdn\        BenchmarkDotNet exports and logs
    bdn\telemetry\  sampled traces, kept for manual inspection only
    logs\       build.log, list-cases.log, host.log
  reports\<before>-vs-<after>-<yyyyMMdd-HHmmss>.html   compare
  reports\<name>-<yyyyMMdd-HHmmss>.html                 open
```

The store is in the invoking checkout for both working-tree and `-Ref` runs. `artifacts/`
is already ignored (`.gitignore`), so results survive branch switches but are removed by
artifact cleanup or worktree deletion.

## Run artifact: `run.json`, schema 1

One normalized record per benchmark case. Platform and extension summaries are derived by
grouping.

```json
{
  "schemaVersion": 1,
  "name": "after",
  "createdAtUtc": "2026-12-16T06:40:00Z",
  "source": {
    "kind": "workingTree",
    "requestedRef": null,
    "commit": "<40 hex>",
    "dirty": true,
    "dirtyHash": "sha256:<hex>",
    "changedPaths": ["src/CLI/Program.cs"]
  },
  "build": { "configuration": "Release", "sdkVersion": "10.0.100", "log": "logs/build.log" },
  "environment": {
    "machineName": "<host>",
    "processor": "<cpu model>",
    "logicalCores": 16,
    "os": "<os version>",
    "runtime": ".NET 10.0.1",
    "benchmarkDotNet": "0.13.12"
  },
  "selection": { "platform": "CLI", "extension": "Resources", "benchmark": "ListResourceGroups" },
  "hostExitCode": 0,
  "cases": [
    {
      "id": "CLI/Resources/ResourceGroupBenchmarks.ListResourceGroups",
      "platform": "CLI",
      "extension": "Resources",
      "class": "ResourceGroupBenchmarks",
      "method": "ListResourceGroups",
      "parameters": {},
      "displayName": "CLI: List RG",
      "settings": { "warmupCount": 10, "iterationCount": 10, "invocationCount": 1, "unrollFactor": 1, "outlierMode": "RemoveAll" },
      "outcome": "succeeded",
      "reason": null,
      "statistics": {
        "n": 10,
        "mean": 12000000,
        "median": 11000000,
        "stdDev": 400000,
        "min": 10000000,
        "max": 14000000,
        "ci999Lower": 11500000,
        "ci999Upper": 12500000,
        "allocatedBytes": 812345
      },
      "export": "bdn/results/Benchmark.CLI.ResourceGroupBenchmarks-report-full-compressed.json",
      "log": "bdn/<class log>.log"
    }
  ]
}
```

Rules:

- `selection` values are `null` when the filter was omitted.
- Case identity is `id` plus `parameters`. `displayName` is a label only.
- Times are nanoseconds. `statistics` is `null` unless `outcome` is `succeeded`.
- `outcome` is `succeeded`, `failed` (present in the export without usable statistics), or
  `notRun` (expected but absent from the export, for example after a `GlobalSetup`
  failure). `reason` and `log` point to evidence for the latter two.
- Unselected cases are not stored; `compare` derives them from the other run's `selection`.
- Paths are relative to the run directory.
- The tool rejects an unsupported `schemaVersion`.

## `compare` and the report

`compare` loads both runs, builds the tool incrementally, renders the report, and opens it.
It never fetches, builds the product, or runs benchmarks. Comparison rows are computed on
demand; no comparison JSON is persisted.

### Compatibility

| Difference | Effect |
| --- | --- |
| Case `settings` | That case is incompatible. |
| `environment.machineName` or `environment.processor` | Every case is incompatible; the report shows a banner. The processor check is skipped when either side's processor is `unknown`. |
| `build.configuration` | Every case is incompatible; the report shows a banner. |
| `environment.runtime`, `os`, or `benchmarkDotNet` | Cases are compared; the report header shows a warning. |

### Case classification

Applied to the union of case identities in both runs. A run "selects" a case when the case
matches every non-null field of that run's `selection`.

| Status | Rule | Delta |
| --- | --- | --- |
| Compared | Both `succeeded` and compatible. Verdict: regression if Δ% > +15, improvement if Δ% < −15, otherwise unchanged. | Yes |
| Incompatible | Both `succeeded`, but not compatible. Lists the differences. | No |
| Failed | In both runs, `failed` or `notRun` on at least one side. Shows reasons and logs. | No |
| Before only — not selected | In before; after's selection excludes it. | No |
| Before only — missing | In before; after's selection includes it, but after has no such case. | No |
| After only — not selected | In after; before's selection excludes it. | No |
| After only — missing | In after; before's selection includes it, but before has no such case. | No |

One-sided rows also show that side's outcome, so a before-only case that failed still shows
its reason.

Δ is `after.mean − before.mean`; Δ% is `Δ / before.mean × 100`. Missing measurements never
become zero timings or improvements. Unmatched cases are always shown. If no case is
compared, the report headline is **"No comparable benchmarks."**

### Report layout

One self-contained HTML file with inline CSS and native `<details>` elements, no scripts
or external assets:

1. **Header:** each side's name, commit, requested ref, uncommitted-change marker and
   changed paths, settings, environment, and compatibility warnings or banners.
2. **Coverage summary:** counts per status and "Conclusions apply only to the N compared
   cases." There is no summed suite score.
3. **Platform → extension sections**, collapsible. Headings show counts, for example
   `Resources — 3 compared · 1 regression · 2 before-only`.
4. **Benchmark rows:** display name (id on hover), before mean ± SD, after mean ± SD, Δ,
   Δ%, CV% for each side, and verdict or status.
5. **Row diagnostics**, expandable: n, median, min, max, 99.9% confidence interval,
   allocated bytes, reasons, and relative links to each side's export and log.

`compare` exits `0` regardless of verdicts, which are advisory. It exits non-zero when a run
is missing (listing available runs), unreadable, or has an unsupported schema.

## `open` and the single-run report

`open <name>` loads one run, builds the tool incrementally, renders
`reports\<name>-<yyyyMMdd-HHmmss>.html`, and opens it. Like `compare`, it never fetches, builds
the product, or runs benchmarks, and it takes no filters. A missing run fails and lists the
available runs; a second name or any of `-Ref`, `-Platform`, `-Extension`, or `-Benchmark` is
rejected. An unreadable `run.json` or an unsupported schema makes the tool exit `2`, and no
report is written.

The report uses the same style and conventions as the comparison report, with one value
column instead of before and after:

1. **Headline:** "N of M expected cases succeeded.", or "No successful benchmarks." when none
   did.
2. **Run table:** name, commit, uncommitted-change marker and changed paths, source, selection,
   settings, machine, OS, runtime, BenchmarkDotNet, host exit code, and creation time.
3. **Coverage:** succeeded, failed, and not-run counts, and "Only selected cases are recorded."
4. **Platform → extension sections**, collapsible. Headings show counts, for example
   `Resources — 3 succeeded · 1 failed`.
5. **Benchmark rows:** display name (id on hover), mean ± SD, median, CV%, and outcome. Failed
   and not-run cases show `—` in every value column, never `0`.
6. **Row diagnostics**, expandable: outcome and reason, n, min, max, 99.9% confidence
   interval, allocated bytes, settings, and relative links to the export and log.

### Shared report parts

Both writers use `Report\HtmlParts.cs` for the CSS, HTML escaping, the `—` marker, the settings
description, evidence links, the page header and footer, and the row definitions of the run
table and the diagnostics table. Each row definition is a label plus a value function over a
run or a case; the comparison writer renders it with two value columns, and the single-run
writer (`Report\RunReportWriter.cs`) with one. The comparison report's output is unchanged
except that its run table gains a "Host exit code" row, because both reports share the row
definitions.

## Errors

| Situation | Behavior |
| --- | --- |
| `git fetch origin main` fails or a SHA does not resolve | Stop before creating a worktree. |
| Build fails | Stop and print the `build.log` path in `runs\.<name>.partial\logs\`. A `-Ref` worktree is kept. Nothing is published. |
| Host lacks `--list-cases` | "`<sha8>` predates local perf support." Nothing is published. |
| Invalid or empty selection, such as `Storage` with `ListResourceGroups` | The host exits non-zero during `--list-cases`, listing valid values, before any benchmark runs. |
| Some cases fail during measurement | Publish the run with `failed` or `notRun` cases; `run` exits `1`. |
| Interrupted run | Only `.<name>.partial` remains; the previous `<name>` is intact. The next run removes the partial. |
| Two benchmark hosts in one checkout | Not detected. Scratch paths are shared per checkout, so do not run them concurrently. `-Ref` runs use their own worktree. |

## Testing

- `tools\Perf\Azclips.Perf.Tool.Tests`
  - Normalize: succeeded case; case without statistics becomes `failed`; expected case
    absent from the export becomes `notRun`; resolved settings are carried through.
  - Compare: each classification status; ±15% verdict boundaries; run-level machine
    mismatch makes every case incompatible; "No comparable benchmarks."; a missing case
    never yields a zero delta.
  - Single-run report: headline counts and "No successful benchmarks."; failed and not-run
    rows show `—`, never `0`; platform → extension grouping; escaping; export and log links;
    the `report` verb writes the file with links relative to the reports directory. The
    existing comparison-report tests pass unchanged, which guards the shared-parts refactor.
- `tests\Benchmark.Tests`: selector resolution and validation (method and `Class.Method`,
  extension intersection, unknown names), and the 5,000/5,000 defaults when no override is
  given.
- Manual smoke test: `run before`, then
  `run after -Platform CLI -Extension Resources -Benchmark ListResourceGroups`, then
  `compare before after`, then `open after`.
- `tests\Perf.Tests`: Pester tests for `tools\Perf\Perf.Functions.ps1` (run names, source resolution and dirty identity, worktrees, support check, atomic publish), run by the `perf-script-tests` job in `.github\workflows\build-and-test.yml`.

## Documentation

- `tests\Benchmark\README.md`: the new host options, and a "Compare local changes" section
  covering the three commands, storage, report interpretation, and the measurement counts.
- `eng-docs\spec\benchmark-workflows.md`: `[MeasurementCounts]`, the `BenchmarkConfigFactory`
  and `Selection\` layers, and a link to this design doc with a note that cached-authentication
  and timing-boundary behavior is unchanged. The run schema is documented here only. It no
  longer lists `ChartGenerator` or its chart files, and points to `perf.ps1 open` for
  per-run reports.

## Decisions

| Topic | Decision |
| --- | --- |
| `-Ref` revisions whose host predates this work | Fail clearly; `-Ref main` works once this work merges. |
| Startup benchmarks | Excluded. |
| Duplicate run name | Replace only after the new run is complete. |
| Compare and report language | C#, as a standalone tool built incrementally on demand. |
| Result source | Post-process BenchmarkDotNet exports, with the host providing the expected case list. |
| Incompatible measurements | Settings, machine, and build configuration. Runtime, OS, and BenchmarkDotNet differences warn. |
| Verdict | Fixed ±15% threshold. |
| Location | `tools\Perf\`. |
| `-Ref` worktree cleanup | Remove on success; keep on failure. |
| Measurement counts | Each class's `[MeasurementCounts]` (5000 for most) unless `run -WarmupCount`/`-IterationCount` is given; a closing warning when either is below 5000. |
| Git warnings | Never recorded as changed paths; `perf.ps1` keeps git's stderr out of command output. |
| Single-run report | `open <name>`, tables only, same style as the comparison report; `run` does not create one. |
| Report generator | Only `Azclips.Perf.Tool`; the benchmark host's `ChartGenerator` is removed. |
| Shared report code | `HtmlParts` holds the styling, escaping, links, and run-table and diagnostics row definitions used by both writers. |
