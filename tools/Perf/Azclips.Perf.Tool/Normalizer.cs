// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Bdn;
using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool;

/// <summary>Turns the expected cases and BenchmarkDotNet's exports into one record per case.</summary>
internal static class Normalizer
{
    internal const string NotRunReason =
        "No result in the BenchmarkDotNet export; the class may have failed to build or set up. See the log.";

    internal const string FailedReason =
        "The BenchmarkDotNet export has no usable statistics for this case. See the log.";

    /// <param name="logPaths">BenchmarkDotNet logs relative to the run directory.</param>
    /// <param name="machine">The machine identity; its OS, runtime, and BenchmarkDotNet fields are filled from the exports.</param>
    internal static RunRecord Normalize(
        RunContext context,
        CaseListDocument cases,
        IReadOnlyList<BdnReport> reports,
        IReadOnlyList<string> logPaths,
        EnvironmentInfo machine)
    {
        var exported = new Dictionary<string, (BdnReport Report, BdnBenchmark Benchmark)>(StringComparer.Ordinal);
        foreach (var report in reports)
        {
            foreach (var benchmark in report.Benchmarks)
            {
                exported[benchmark.FullName] = (report, benchmark);
            }
        }

        var host = reports.Count > 0 ? reports[0].Host : null;
        var environment = machine with
        {
            Os = host?.OsVersion,
            Runtime = host?.RuntimeVersion,
            BenchmarkDotNet = host?.BenchmarkDotNetVersion,
        };

        var records = cases.Cases.Select(entry => ToRecord(entry, exported, logPaths)).ToArray();

        return new RunRecord(
            RunJson.SchemaVersion, context.Name, context.CreatedAtUtc, context.Source, context.Build,
            environment, context.Selection, context.HostExitCode, records);
    }

    /// <summary><c>Namespace.Type.Method(P: 1)</c> → <c>Namespace.Type</c>, the prefix of the class's log and report.</summary>
    internal static string TypeFullName(string fullName)
    {
        var name = fullName.Split('(', 2)[0];
        var dot = name.LastIndexOf('.');
        return dot < 0 ? name : name[..dot];
    }

    private static CaseRecord ToRecord(
        CaseListEntry entry,
        Dictionary<string, (BdnReport Report, BdnBenchmark Benchmark)> exported,
        IReadOnlyList<string> logPaths)
    {
        var prefix = TypeFullName(entry.FullName) + "-";
        var log = logPaths.FirstOrDefault(path => Path.GetFileName(path).StartsWith(prefix, StringComparison.Ordinal));

        if (!exported.TryGetValue(entry.FullName, out var found))
        {
            return Record(entry, CaseOutcome.NotRun, NotRunReason, null, null, log);
        }

        return found.Benchmark.Statistics is { } statistics
            ? Record(entry, CaseOutcome.Succeeded, null, statistics, found.Report.RelativePath, log)
            : Record(entry, CaseOutcome.Failed, FailedReason, null, found.Report.RelativePath, log);
    }

    private static CaseRecord Record(
        CaseListEntry entry,
        CaseOutcome outcome,
        string? reason,
        CaseStatistics? statistics,
        string? export,
        string? log) =>
        new(entry.Id, entry.Platform, entry.Extension, entry.Class, entry.Method, entry.Parameters,
            entry.DisplayName, entry.FullName, entry.Settings, outcome, reason, statistics, export, log);
}
