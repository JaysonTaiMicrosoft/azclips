# Benchmarks in CI

CI benchmarks show how a pull request affects Azure CLI and PowerShell performance.
This guide walks through running benchmarks in CI, finding the results, and
deciding what to do with them.

## What makes CI runs comparable?

CI benchmarks run on a dedicated Azure Pipelines pool (`pool-ubuntu-2404-fix-hw`) with consistent hardware. Most command benchmarks use 5,000 warmup and 5,000 measured iterations to reduce noise.

Command benchmarks use stubbed Azure responses and cached authentication to isolate client-side work. Compare CI results against the CI baseline and local runs only against other local runs.

## 1. Run the benchmarks

Open or update a pull request targeting `main`. The Azure Pipelines PR build
checks what changed and selects the benchmarks to run:

- Changes to shared core code or benchmark infrastructure run the full suite.
- Changes scoped to an extension or module run the benchmarks for that extension.

> NOTE: Builds after merges to `main` also run affected benchmarks and update the [benchmark history dashboards](../../tests/Benchmark/README.md#results-and-dashboards).

## 2. Find the results

When the run finishes, the results will be made available via a PR comment and looks like the following

![Benchmark results PR comment comparing each case with main, with the build summary link highlighted](images/benchmarks/ci-pr-comment.png)

Clicking the build summary navigates to the build summary which provides a high level trace break down of how much time was spent in each instrumented section of a command.

![Side-by-side telemetry trace trees for main and the PR, showing time and percentage change per span](images/benchmarks/ci-trace-comparison.png)

## 3. Review the results and act on them

Performance warnings are **advisory by design**. A tracked case more than 15%
slower than baseline is flagged, but the slowdown does not block the PR. A
benchmark that fails to run can still fail CI.

1. **Decide whether to act.** Because CI won't block a slowdown, the PR's
   reviewers and code owners are responsible for deciding whether it needs
   fixing or is an acceptable tradeoff. Discuss the result in the PR.
2. **Check whether the change is real.** Look at the mean, standard deviation,
   and percentage change together: a small shift can be ordinary run-to-run
   variation. Compare with the dashboard history to see whether the case is
   usually noisy.
3. **Find where the time went.** Use the trace trees to see which part of the
   command got slower.
4. **Investigate locally if needed.** Use the
   [local benchmarking guide](run-benchmarks-locally.md) to run the same case
   before and after the change with matching settings. Use the
   [Jaeger setup guide](https://github.com/Azure/azclips/blob/main/eng-docs/howto/view-local-telemetry.md)
   and [performance diagnosis guide](diagnose-performance.md) to find where
   time is spent, then rerun the local comparison to confirm the fix.