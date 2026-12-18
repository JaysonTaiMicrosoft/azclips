// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Globalization;
using System.Reflection;
using Benchmark.Selection;
using Benchmark.Telemetry;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;
using Tests.Common.Utilities;

namespace Benchmark;

public class Program
{
    public static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception ex) when (ex is ArgumentException or BenchmarkSelectionException)
        {
            Console.Error.WriteLine($"[Benchmark] {ex.Message}");
            return 2;
        }
    }

    private static int Run(string[] args)
    {
        // Parse arguments
        var productFilter = ParseProductFilter(args);
        var ciMode = ParseCiMode(args);
        var extensionFilter = ParseExtensionFilter(args);
        var listMode = ParseListMode(args);
        var countsOverride = ParseCountsOverride(args);
        if (countsOverride is not null && string.Equals(productFilter, "STARTUP", StringComparison.Ordinal))
        {
            throw new ArgumentException("--warmup-count and --iteration-count apply to CLI and PS command benchmarks only.");
        }

        var selection = new BenchmarkSelection(productFilter, extensionFilter, ParseOption(args, "--benchmark"));
        var isStartup = string.Equals(productFilter, "STARTUP", StringComparison.Ordinal);
        // tools/Perf/perf.ps1 detects support by searching Program.cs for this literal, so it must stay in this file.
        var listCasesPath = ParseOption(args, "--list-cases");
        if (isStartup && (selection.Benchmark is not null || listCasesPath is not null))
        {
            throw new ArgumentException("--benchmark and --list-cases apply to CLI and PS command benchmarks only.");
        }
        var filter = selection.ToFilter();

        // Handled before --list: tools/Perf/perf.ps1 passes both, so a host that predates
        // --list-cases only lists its classes instead of running the whole suite.
        if (listCasesPath is not null)
        {
            var selected = SelectionResolver.Resolve(selection, BenchmarkCatalog.CommandTypes());
            var cases = CaseList.Build(selected, t => BenchmarkConfigFactory.Create(t, Path.GetTempPath(), countsOverride, filter));
            CaseList.Write(listCasesPath, cases);
            Console.WriteLine($"[Benchmark] Wrote {cases.Count} expected case(s) to {listCasesPath}");
            return 0;
        }

        if (ciMode)
        {
            Console.WriteLine("[Benchmark] CI mode: outputs use a stable path");
        }

        if (ParseLocalMode(args))
        {
            Console.WriteLine("[Benchmark] --local/-l is accepted for compatibility; results are always local artifacts");
        }

        if (listMode)
        {
            var discovered = isStartup ? GetStartupBenchmarkTypes() : SelectionResolver.Resolve(selection, BenchmarkCatalog.CommandTypes());
            Console.WriteLine($"[Benchmark] Discovered {discovered.Length} class(es):");
            foreach (var t in discovered)
            {
                var ext = t.GetCustomAttribute<BenchmarkExtensionAttribute>()?.Name;
                Console.WriteLine(ext is null
                    ? $"  - Startup / {t.Name}"
                    : $"  - {ext} / {BenchmarkCatalog.ProductOf(t)} / {t.Name}");
            }
            return 0;
        }

        var timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");

        var artifactsPath = ParseOption(args, "--artifacts") is { } explicitArtifacts
            ? Path.GetFullPath(explicitArtifacts)
            : ciMode
                ? Path.Combine(RepoLocator.GetRepoRoot(), "artifacts", "Benchmark", "ci", extensionFilter ?? "ALL", productFilter ?? "ALL")
                : Path.Combine(RepoLocator.GetRepoRoot(), "artifacts", "Benchmark", timestamp);

        // Benchmarks write telemetry to a stable staging path because their child processes cannot
        // know artifactsPath. Clear it first so post-run collection can only pick up this run.
        var telemetryStagingRoot = BenchmarkTelemetryArtifacts.StagingRoot(RepoLocator.GetRepoRoot());
        DirectoryUtils.TryDeleteDirectory(telemetryStagingRoot);

        // Get benchmark types based on --product filter
        var benchmarkTypes = isStartup ? GetStartupBenchmarkTypes() : SelectionResolver.Resolve(selection, BenchmarkCatalog.CommandTypes());

        Console.WriteLine($"[Benchmark] Running {benchmarkTypes.Length} benchmark class(es): {string.Join(", ", benchmarkTypes.Select(t => t.Name))}");

        // Run all matching benchmarks directly (no interactive menu).
        // .ToArray() materializes the runs so every class executes even if an
        // earlier one fails — failures are aggregated post-hoc into the exit code.
        var summaries = benchmarkTypes
            .Select(t => BenchmarkRunner.Run(t, BenchmarkConfigFactory.Create(t, artifactsPath, countsOverride, filter)))
            .ToArray();

        CollectTelemetry(telemetryStagingRoot, Path.Combine(artifactsPath, "telemetry"));

        var failures = new List<string>();
        foreach (var s in summaries)
        {
            failures.AddRange(InspectSummary(s));
        }

        // Generate charts (local artifacts) for whatever did succeed — gives the
        // human at the terminal the full picture even on a partial failure.
        ChartGenerator.Generate(artifactsPath, timestamp, summaries);

        if (failures.Count == 0)
        {
            Console.WriteLine("\n[Benchmark] PASS — all benchmarks completed successfully.");
            return 0;
        }

        Console.WriteLine($"\n[Benchmark] FAIL — {failures.Count} failure(s):");
        foreach (var f in failures)
        {
            Console.WriteLine($"  - {f}");
        }
        return 1;
    }

    /// <summary>
    /// Inspect a single BenchmarkDotNet <see cref="Summary"/> for failure signals
    /// and return a list of human-readable failure descriptions.
    /// </summary>
    /// <remarks>
    /// BenchmarkDotNet swallows exceptions thrown inside [Benchmark], [GlobalSetup],
    /// and [GlobalCleanup] methods. They surface only via <see cref="Summary"/> state:
    /// failed reports, missing reports, or critical validation errors. This helper
    /// translates that state into a flat list the runner can use to set a non-zero
    /// exit code.
    /// </remarks>
    private static List<string> InspectSummary(Summary summary)
    {
        var failures = new List<string>();

        // Prefer a discovered case for the type name; fall back to the run title
        // (e.g. when validation prevented case discovery from completing).
        var typeName = summary.BenchmarksCases.FirstOrDefault()?.Descriptor.Type.Name
            ?? summary.Title
            ?? "<unknown>";

        if (summary.HasCriticalValidationErrors)
        {
            failures.Add($"[Validation] {typeName}: critical validation errors");
            foreach (var err in summary.ValidationErrors.Where(v => v.IsCritical))
            {
                failures.Add($"    {err.Message}");
            }
        }
        else if (summary.Reports.Length == 0)
        {
            // BDN emits an empty report set when [GlobalSetup] throws or no
            // case could run for some other non-validation reason.
            failures.Add($"[Setup] {typeName}: no reports produced (likely GlobalSetup failure)");
        }

        foreach (var report in summary.Reports.Where(r => !r.Success))
        {
            // ConsoleLogger.Default already prints the stack trace separately;
            // this entry just ensures the failure is named in the final verdict.
            failures.Add($"[Benchmark] {typeName}.{report.BenchmarkCase.Descriptor.WorkloadMethodDisplayInfo}: failed");
        }

        return failures;
    }

    /// <summary>
    /// Startup benchmark classes. Warm always runs; cold runs only when OS page-cache eviction
    /// is available on this machine (otherwise it is skipped with a log — never reported as
    /// cold-but-actually-warm).
    /// </summary>
    private static Type[] GetStartupBenchmarkTypes()
    {
        var types = new List<Type>
        {
            typeof(Startup.CliWarmStartupBenchmarks),
            typeof(Startup.PsWarmStartupBenchmarks),
        };

        if (Startup.StartupEviction.IsAvailable())
        {
            types.Add(typeof(Startup.CliColdStartupBenchmarks));
            types.Add(typeof(Startup.PsColdStartupBenchmarks));
        }
        else
        {
            Console.WriteLine(
                $"[Startup] cold eviction unavailable ({Startup.StartupEviction.DescribeUnavailable()}) — skipping cold startup benchmarks");
        }

        return types.ToArray();
    }

    /// <summary>
    /// Moves the pruned per-benchmark telemetry files into this run's artifacts folder.
    /// </summary>
    /// <remarks>Never throws and never contributes to the failure list.</remarks>
    private static void CollectTelemetry(string stagingRoot, string destination)
    {
        try
        {
            var files = Directory.Exists(stagingRoot)
                ? Directory.GetFiles(stagingRoot, "*.jsonl")
                : Array.Empty<string>();

            if (files.Length == 0)
            {
                Console.WriteLine("[Telemetry] No telemetry was produced by this run");
                return;
            }

            Directory.CreateDirectory(destination);
            foreach (var file in files)
            {
                File.Move(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
            }

            Console.WriteLine($"[Telemetry] Collected {files.Length} file(s) into {destination}");
            DirectoryUtils.TryDeleteDirectory(stagingRoot);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Telemetry] Collection failed, benchmarks unaffected: {ex.Message}");
        }
    }

    private static string? ParseProductFilter(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--product" && i + 1 < args.Length)
            {
                return args[i + 1].ToUpperInvariant();
            }
            if (args[i].StartsWith("--product="))
            {
                return args[i].Substring("--product=".Length).ToUpperInvariant();
            }
        }
        return null;
    }

    private static bool ParseLocalMode(string[] args)
    {
        return args.Any(arg => arg == "--local" || arg == "-l");
    }

    private static bool ParseCiMode(string[] args)
    {
        return args.Any(arg => arg == "--ci");
    }

    private static string? ParseExtensionFilter(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--extension" && i + 1 < args.Length)
            {
                return args[i + 1].ToUpperInvariant();
            }
            if (args[i].StartsWith("--extension="))
            {
                return args[i].Substring("--extension=".Length).ToUpperInvariant();
            }
        }
        return null;
    }

    private static bool ParseListMode(string[] args)
    {
        return args.Any(arg => arg == "--list");
    }

    /// <summary>Returns the option value, or <see langword="null"/> only if the option is absent.</summary>
    private static string? ParseOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length; i++)
        {
            string? value;
            if (args[i] == name)
            {
                value = i + 1 < args.Length ? args[i + 1] : null;
            }
            else if (args[i].StartsWith(name + "=", StringComparison.Ordinal))
            {
                value = args[i][(name.Length + 1)..];
            }
            else
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(value) || value.StartsWith("--", StringComparison.Ordinal) || value == "-l")
            {
                throw new ArgumentException($"{name} requires a value.");
            }
            return value;
        }
        return null;
    }

    private static MeasurementCounts? ParseCountsOverride(string[] args)
    {
        var warmup = ParsePositiveInt(args, "--warmup-count");
        var iterations = ParsePositiveInt(args, "--iteration-count");
        if (warmup is null && iterations is null)
        {
            return null;
        }
        if (warmup is null || iterations is null)
        {
            throw new ArgumentException("--warmup-count and --iteration-count must be given together.");
        }
        return new MeasurementCounts(warmup.Value, iterations.Value);
    }

    private static int? ParsePositiveInt(string[] args, string name)
    {
        var text = ParseOption(args, name);
        if (text is null)
        {
            return null;
        }
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value <= 0)
        {
            throw new ArgumentException($"{name} must be a positive integer, got '{text}'.");
        }
        return value;
    }
}
