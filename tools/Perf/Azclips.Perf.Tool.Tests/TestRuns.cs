// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool.Tests;

internal static class TestRuns
{
    internal static readonly CaseSettings LocalSettings = new(10, 10, 1, 1, "RemoveAll");

    /// <summary>A case with a mean of <paramref name="mean"/> nanoseconds, 5% standard deviation.</summary>
    internal static CaseRecord Case(
        string method,
        double? mean,
        CaseOutcome outcome = CaseOutcome.Succeeded,
        string platform = "CLI",
        string extension = "Resources",
        string @class = "ResourceGroupBenchmarks",
        CaseSettings? settings = null)
    {
        var statistics = outcome == CaseOutcome.Succeeded && mean is { } m
            ? new CaseStatistics(10, m, m, m * 0.05, m * 0.9, m * 1.1, m * 0.95, m * 1.05, 1000)
            : null;
        return new CaseRecord(
            $"{platform}/{extension}/{@class}.{method}", platform, extension, @class, method,
            new Dictionary<string, string>(), $"{platform}: {method}", $"Benchmark.{platform}.{@class}.{method}",
            settings ?? LocalSettings, outcome, outcome == CaseOutcome.Succeeded ? null : "setup failed", statistics,
            outcome == CaseOutcome.NotRun ? null : $"bdn/results/Benchmark.{platform}.{@class}-report-full-compressed.json",
            $"bdn/Benchmark.{platform}.{@class}-20261216-000000.log");
    }

    internal static RunRecord Run(
        string name,
        IReadOnlyList<CaseRecord> cases,
        Selection? selection = null,
        string machine = "machine-1",
        string runtime = ".NET 10.0.1") =>
        new(RunJson.SchemaVersion, name, DateTimeOffset.Parse("2026-12-16T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture),
            new SourceInfo("workingTree", null, new string('a', 40), false, null, []),
            new BuildInfo("Release", "10.0.404", "logs/build.log"),
            new EnvironmentInfo(machine, "Test CPU", 8, "Windows 11", runtime, "0.13.12"),
            selection ?? new Selection(null, null, null), 0, cases);
}
