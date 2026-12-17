# How benchmarks work

For run commands, dashboards, and measurement scope, start with the
[Benchmark README](../../tests/Benchmark/README.md). To add a case, use
[Add a benchmark](../howto/add-benchmark.md).

## Architecture

The suite has three layers: a runner, benchmark cases that invoke the real product,
and reporting. It uses [BenchmarkDotNet](https://benchmarkdotnet.org/) for execution
and statistics; the surrounding code supplies controlled inputs and publishes results.

| Layer | Responsibility |
| --- | --- |
| `Program.cs` | Parse filters, discover classes, write the expected case list, configure BenchmarkDotNet, collect traces, and return the overall exit code |
| `BenchmarkConfigFactory` | Build each class's BenchmarkDotNet configuration and resolve measurement counts |
| `Selection\` | Catalog command classes, validate product, extension, and benchmark filters, and write the case list |
| `BenchmarkBase` | Load per-method HTTP fixtures and configure isolated authentication and profile stores |
| `CLIBenchmarkBase` / `PSBenchmarkBase` | Stage product dependencies and manage per-iteration DI, telemetry, and execution environments |
| Command benchmark classes | Invoke a specific CLI command or PowerShell cmdlet with fixed inputs |
| `StartupBenchmarkBase` and startup classes | Launch real child processes through the resolve-only seam |
| `ChartGenerator` | Convert successful BenchmarkDotNet results into local HTML charts and JSON summaries |
| Workflows and aggregation script | Select CI suites, compare history, publish dashboards, and aggregate trace trees |

The runner discovers command classes by base type and `[BenchmarkExtension]`; startup
classes are registered separately. BenchmarkDotNet runs benchmark cases in generated
child processes. **In-process command execution** means the CLI or cmdlet runs inside
that benchmark process, not that every case shares the runner's process.

All selected classes run before the runner inspects their summaries. Failed reports,
missing reports, and critical validation errors produce a final `FAIL` and nonzero exit
code. Charts can still contain successful cases from a partially failed run; their
presence alone does not mean the run passed. Trace collection failures are logged but
do not change the benchmark exit code.

### Directory structure

```text
tests\Benchmark\
  Program.cs                     Runner and benchmark discovery
  BenchmarkBase.cs               Shared command setup and isolation
  BenchmarkExtensionAttribute.cs Extension identity used by discovery and CI
  BenchmarkConfigFactory.cs      Per-class BenchmarkDotNet configuration and measurement counts
  ChartGenerator.cs              Local HTML and JSON reports
  Auth\                          Synthetic MSAL cache and network tripwire
  CLI\                           CLI base class, extension resolution, and cases
  PS\                            PowerShell base class, manifest staging, and cases
  Selection\                     Class catalog, filter validation, and case list
  Startup\                       Fresh-process cases and OS page-cache eviction
  Fixtures\
    MsalCache.seed.json           Synthetic authentication cache template
    <extension>\<method>.json     Shared CLI/PowerShell HTTP response bodies
  Stubs\                         Fixture loader and terminating HTTP handler
  Telemetry\                     Stage tracking, file capture, and trace sampling
```

Related code outside the project:

- `tests\Benchmark.Tests`: fixture matching and terminating HTTP handler tests.
- `tests\Common\Utilities\BenchmarkProfileStore.cs`: isolated profile-store seeding.
- `.azure-pipelines\templates\dist\jobs\benchmark-suite.yml`: CI execution and collection.
- `.github\workflows\benchmark-comment.yml`, `benchmark-publish.yml`, and
  `deploy-dev-dashboards.yml`: PR reporting and GitHub Pages publishing.
- `devops\scripts\benchmark\detect_benchmark_changes.py` and
  `aggregate_benchmark_traces.py`: suite selection and trace analysis.

## Command measurement

[CLI](../../tests/Benchmark/CLI/CLIBenchmarkBase.cs) and
[PowerShell](../../tests/Benchmark/PS/PSBenchmarkBase.cs) command benchmarks use
BenchmarkDotNet with one invocation per iteration, the warmup and measured iteration counts
from `[MeasurementCounts]` (5,000 each by default, 1,000 for the Federated Identity Credential
classes), `OutlierMode.RemoveAll`, and memory diagnostics.

`[MeasurementCounts]` replaces BenchmarkDotNet's `[WarmupCount]` and `[IterationCount]`, which
BenchmarkDotNet applies after the runner's configuration and therefore cannot be overridden. The
runner turns the attribute into a job setting that `--warmup-count` and `--iteration-count`
replace. Startup classes keep their own `[SimpleJob]` settings, and the override is rejected for
`--product STARTUP`.

CLI calls `Core.Cli.Program.Main` in-process. Extensions are staged into
`artifacts\Benchmark\home\extensions` and resolved through the production loaders and
registry. The extension assembly load context is cached for the process lifetime, so
steady-state command timings do not represent a fresh process or cold assembly load.

PowerShell uses an in-process runspace. Each iteration creates a runspace and imports
the target module **before** timing the cmdlet. `PSManifestStager` copies the module and
its `RequiredModules` closure into `artifacts\Benchmark\PS`, rewriting DLL references to
Release artifacts. It does not depend on running `Set-ModuleConfiguration.ps1`.

### Real services and controlled inputs

| Component | Benchmark behavior |
| --- | --- |
| HTTP | `StubHttpTerminateHandler` answers from the method's fixture; an unmatched request fails |
| Authentication | Real `MsalAuthService` reads a synthetic, isolated on-disk token cache |
| Profiles | Real `ProfileService` reads an isolated file-backed store, reseeded before each iteration |
| CLI telemetry | Production service/provider with the exporter redirected to benchmark files |
| PowerShell telemetry | Production service/provider with a benchmark file sender; module-import traces are filtered out |

The MSAL fixture stamps token expiry into the future and supplies a throwing HTTP client
factory: authentication must resolve from cache, never refresh over the network.
`VerifyAuthFixture()` verifies the real service and cache hit during global setup.
Data-plane cases can override `AuthenticationScopes`; Key Vault uses
`https://vault.azure.net/.default` rather than the default ARM scope.

HTTP fixtures contain response bodies, not recordings or arbitrary status/header definitions.
The handler returns HTTP 200 with `Retry-After: 0`. Multi-step commands still build and
process their requests, but fixture responses remove service latency and polling delays.
Key Vault pagination and pending-certificate reads exercise command logic, not real
certificate generation or cryptography.

### HTTP fixtures

Each method loads `Fixtures\<extension>\<method>.json`, lowercasing only the first
character of each name. CLI and PowerShell share the fixture when their extension and
method names match. Files are copied to the build output automatically.

Fixture keys use `METHOD /path[?query]`:

- Hosts and `api-version` are ignored. Other query parameters must match; order does not matter.
- Matching is case-insensitive and ignores trailing path slashes. There are no wildcards.
- ARM paths drop the prefix through the first `/providers`, or just `/subscriptions/{id}`
  when there is no provider segment. A VM key starts with `/Microsoft.Compute/virtualMachines`.
- Include every orchestrator request, pagination URL, and LRO follow-up read. Keep response
  bodies minimal but sufficient for the command logic.
- Use `null` for an empty response body. Status codes and headers cannot be customized:
  the handler always returns HTTP 200 and `Retry-After: 0`.

Missing files fail setup; unmatched requests fail with the normalized missing key.
For a complete example, see [Author a benchmark](../howto/add-benchmark.md).

### Setup and cleanup

Global setup locates the repository, loads the method's fixture, seeds and verifies
authentication/profile inputs, stages extensions or modules, and initializes trace capture.
Iteration setup reseeds profiles and re-registers DI overrides. PowerShell also opens its
runspace, imports the module, and resolves telemetry dependencies at this point.

Iteration cleanup disposes the DI container, which clears registrations. CLI also clears
its benchmark-scoped telemetry upload reservation: no in-process uploader runs to remove
it, and accumulated reservations would slow later invocations. PowerShell also
drains telemetry and disposes its runspace. Global cleanup samples measured traces and
removes scratch state. These setup/cleanup hooks are outside the measured region.

Scratch paths are shared within a checkout. Do not run benchmark hosts concurrently there.
Use the SDK pinned in `global.json` and build Release before running. Command cases stage
their own extension/module dependencies and synthetic cache; no Azure sign-in or separate
PowerShell module-staging command is required. `--local` / `-l` remain no-op compatibility
flags, not a separate execution mode.

## Startup measurement

[Startup benchmarks](../../tests/Benchmark/Startup/) launch a fresh `az` or `pwsh` process
for every invocation. `AZCLIPS_BENCH_RESOLVE_ONLY=true` stops the child after command
resolution, before executing the command. PowerShell includes module import in this timing;
manifest staging remains outside it.

- **Warm:** the OS page cache is primed; classes use 10 warmup and 100 measured iterations.
- **Cold:** the OS page cache is evicted before each launch; classes use 100 iterations.
  Windows requires an elevated terminal; Linux requires passwordless `sudo` and
  `/proc/sys/vm/drop_caches`. Eviction affects the whole machine, not just the child.

The runner probes eviction support and skips cold classes when unavailable. A later
eviction failure aborts the cold run rather than reporting warm results as cold.
Startup is selected explicitly with `--product STARTUP`, not through extension discovery.
PowerShell startup requires `pwsh` on `PATH`. Use a dedicated machine for cold runs:
the cache eviction can affect unrelated workloads.

## Local results and scratch directories

The runner writes results to `artifacts\Benchmark\<timestamp>\`, or
`artifacts\Benchmark\ci\<EXTENSION>\<PRODUCT>\` with `--ci`. Filter values are uppercased;
omitted filters use `ALL`. CI mode changes the path, not whether the runner uploads data:
uploading is a separate workflow step.

| Output inside a run directory | Contents |
| --- | --- |
| `benchmark-comparison-*.html` | CLI/PowerShell grouped comparison chart |
| `benchmark-details-*.html` | Detailed timing results |
| `benchmark-summary-*.json` | Simplified chart data |
| `results\` | BenchmarkDotNet full JSON and GitHub-flavored Markdown exports |
| `telemetry\<PRODUCT>.<Class>.<Method>.jsonl` | Sampled command traces, one span per line |

Run both CLI and PowerShell for comparison charts; a single-product run leaves the other
series at zero. Use the full BenchmarkDotNet reports for detailed statistics rather than
the simplified chart JSON, which rounds mean timings.

These are separate from scratch state: `artifacts\Benchmark\home` holds seeded caches,
profiles, and staged CLI extensions; `artifacts\Benchmark\PS` holds staged manifests;
`artifacts\BenchmarkTelemetry` holds raw traces until sampling. They are implementation
working directories, not historical results.

`tools\Perf\perf.ps1` stores named runs under `artifacts\Benchmark\local\` instead; see
[Local performance workflow](local-perf-workflow-design.md). It passes `--artifacts`, so its
BenchmarkDotNet output lands in the run's `bdn\` directory. Cached authentication, stubbed HTTP,
and the measured region are unchanged.

## CI workflow

Benchmarks run in the Azure DevOps `Benchmark` stage of `azclips-alpha-build` (PRs into
`main`) and `azclips-beta-build` (merges to `main`). The stage is enabled with
`run_benchmarks: true`; stable releases skip it. The
[stage template](../../.azure-pipelines/templates/dist/jobs/benchmark-suite.yml) defines:

| Job | Pool | Responsibility |
| --- | --- | --- |
| `DetectBenchmarks` | `pool-ubuntu-2404` | Select extensions and startup |
| `BuildBenchmarks` | `pool-ubuntu-2404` | Build Release once and publish `Benchmark_Build_Outputs` |
| `RunCliBenchmarks`, `RunPsBenchmarks` | `pool-ubuntu-2404-fix-hw` | Run an extension matrix on fixed hardware; 90-minute attempts, one retry |
| `RunStartupBenchmarks` | `pool-ubuntu-2404-fix-hw` | Run startup; 20-minute attempts, one retry |
| `CollectBenchmarks` | `pool-ubuntu-2404` | Compare with `main`, write the build summary, and publish `Benchmark_Results` |

### Suite selection

The [change detector](../../devops/scripts/benchmark/detect_benchmark_changes.py) discovers
extensions from `[BenchmarkExtension("Name")]`. Shared code, fixtures, stubs, telemetry,
benchmark infrastructure, and build-wide inputs select every extension and startup.
Extension source/module or attributed benchmark-class changes select that extension;
startup-only changes select startup. The script defines the exact shared-path set.

PRs compare their merge commit against the target (`HEAD^1..HEAD`); a PR without a merge
commit runs everything. Only PRs targeting `main` are selected. CI and manual builds of
`main` compare with the pipeline's last successful `main` build; an unknown, unavailable,
or non-ancestor baseline selects everything. Manual builds of other branches run everything;
other triggers select nothing. Detection outputs drive the run matrices and collection job.

### Reporting and publishing

The Azure DevOps stage never writes to GitHub. Two default-branch workflows respond to
completed Azure Pipelines check suites, verify the run through the Azure DevOps API,
and anonymously download `Benchmark_Results`:

- [benchmark-comment.yml](../../.github/workflows/benchmark-comment.yml) creates or updates
  one `<!-- benchmark-results -->` PR comment. Same-repository and fork PRs use the same path;
  PR code never executes in this workflow.
- [benchmark-publish.yml](../../.github/workflows/benchmark-publish.yml) appends `main`
  results to dashboard histories and merges trace baselines on `gh-pages`, then dispatches
  [deploy-dev-dashboards.yml](../../.github/workflows/deploy-dev-dashboards.yml).

PR comment results are collapsed by extension under CLI and PowerShell, and by cold/warm
startup. Group headers warn when a tracked benchmark is more than 15% slower than `main`;
expand the group to find flagged rows in the Change column. Cold starts do not trigger
warnings. The Azure DevOps build summary keeps its tables expanded.

Deployment publishes benchmark and coverage dashboards directly from `gh-pages`, without
a local wiki build. Missing benchmark or coverage landing pages fail staging rather than
replacing the site with incomplete output. Coverage completion and changes to deployment
infrastructure can also trigger deployment.

**Regression alerts are advisory.** The PR comparison flags command regressions above
115% of baseline. Warm startup is tracked; cold startup is informational. A slowdown
does not fail the build, but a benchmark execution that still fails after retry does.

### Published data and artifacts

Dashboard histories live on `gh-pages` under `dev/bench/cli`, `dev/bench/ps`,
`dev/bench/startup-cli`, and `dev/bench/startup-ps`. Trace baselines live under
`dev/bench/traces/<EXT>/<PRODUCT>/<Benchmark>.json`.

The collection job publishes reports and averaged trace trees in the `Benchmark_Results`
pipeline artifact. Sampled traces are CI artifacts, not submissions to the normal product
telemetry uploader. Open the Azure DevOps build summary (Extensions tab) for trace
comparisons; the PR comment links there instead of embedding the wide trees.

Only selected extensions refresh on a given `main` push. Each trace baseline records its
own commit and age; an extension's baseline may predate the latest `main` commit.

## Trace analysis

Both command suites capture telemetry throughout warmup and measurement. Raw files are
staged outside the results tree at `artifacts\BenchmarkTelemetry` to avoid scanner activity
interfering with the profile store on Windows. Global cleanup discards warmup traces,
keeps up to 100 evenly spread measured traces per method, and deletes raw files.
The host collects the samples into the run's `telemetry` directory.

The [aggregation script](../../devops/scripts/benchmark/aggregate_benchmark_traces.py) turns samples
into averaged span trees. CI renders PR and `main` trees side by side in the **build summary**,
not in a trace PR comment.

Read `AVG` and the percentage-change column to compare sides. `%ROOT` and bars are relative
to each tree's own root, so bars are **not comparable across the gutter**. Each ASCII `#`
represents a completed 5% of the printed root percentage (20 cells total, truncated).
ASCII keeps columns aligned across browser font fallbacks. A span absent on one side has
a blank row and `n/a` change, rather than a misleading slowdown.

To compare local runs, first build and run each revision using the README instructions.
Keep the baseline sidecars outside the checkout if switching revisions or worktrees.
For example, from PowerShell, replace the two timestamp placeholders with real run directories:

```powershell
# Save the first run's averaged trees
python devops\scripts\benchmark\aggregate_benchmark_traces.py --input artifacts\Benchmark\<baseline-timestamp> --sidecar-out ..\benchmark-baseline

# Compare the second run with them
python devops\scripts\benchmark\aggregate_benchmark_traces.py --input artifacts\Benchmark\<candidate-timestamp> --baseline ..\benchmark-baseline
```

Local sidecars use `LOCAL/<PRODUCT>/<Benchmark>.json`, whereas CI uses the extension
segment. Compare like layouts. Omit `--baseline` for a single-tree view; `--sidecar-out`
is an aggregation-script option, not a benchmark-runner option.
