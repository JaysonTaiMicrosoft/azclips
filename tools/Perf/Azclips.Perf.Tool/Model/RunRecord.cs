// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Azclips.Perf.Tool.Model;

/// <summary>One saved run: <c>artifacts/Benchmark/local/runs/&lt;name&gt;/run.json</c>.</summary>
internal sealed record RunRecord(
    int SchemaVersion,
    string Name,
    DateTimeOffset CreatedAtUtc,
    SourceInfo Source,
    BuildInfo Build,
    EnvironmentInfo Environment,
    Selection Selection,
    int HostExitCode,
    IReadOnlyList<CaseRecord> Cases);

/// <param name="Kind"><c>workingTree</c> or <c>ref</c>.</param>
/// <param name="DirtyHash"><c>sha256:&lt;hex&gt;</c> over uncommitted and untracked changes, or <see langword="null"/> when clean.</param>
internal sealed record SourceInfo(
    string Kind,
    string? RequestedRef,
    string Commit,
    bool Dirty,
    string? DirtyHash,
    IReadOnlyList<string> ChangedPaths);

internal sealed record BuildInfo(string Configuration, string? SdkVersion, string? Log);

/// <param name="Processor">The CPU model, or <c>unknown</c> when it cannot be read.</param>
internal sealed record EnvironmentInfo(
    string MachineName,
    string Processor,
    int LogicalCores,
    string? Os,
    string? Runtime,
    string? BenchmarkDotNet);

/// <summary>The filters a run was asked for; <see langword="null"/> means unfiltered.</summary>
internal sealed record Selection(string? Platform, string? Extension, string? Benchmark);

internal sealed record CaseSettings(int WarmupCount, int IterationCount, int InvocationCount, int UnrollFactor, string OutlierMode);

/// <summary>BenchmarkDotNet statistics in nanoseconds, after outlier removal.</summary>
internal sealed record CaseStatistics(
    int N,
    double Mean,
    double Median,
    double StdDev,
    double Min,
    double Max,
    double? Ci999Lower,
    double? Ci999Upper,
    double? AllocatedBytes);

internal enum CaseOutcome
{
    /// <summary>The export has usable statistics.</summary>
    Succeeded,

    /// <summary>The export contains the case but without usable statistics.</summary>
    Failed,

    /// <summary>The case was expected but is absent from the export.</summary>
    NotRun,
}

/// <param name="Export">The BenchmarkDotNet report, relative to the run directory, or <see langword="null"/>.</param>
/// <param name="Log">The BenchmarkDotNet log, relative to the run directory, or <see langword="null"/>.</param>
internal sealed record CaseRecord(
    string Id,
    string Platform,
    string Extension,
    string Class,
    string Method,
    IReadOnlyDictionary<string, string> Parameters,
    string DisplayName,
    string FullName,
    CaseSettings Settings,
    CaseOutcome Outcome,
    string? Reason,
    CaseStatistics? Statistics,
    string? Export,
    string? Log)
{
    /// <summary>The identity used to match cases across runs: <see cref="Id"/> plus sorted parameters.</summary>
    internal string Key => Parameters.Count == 0
        ? Id
        : $"{Id}({string.Join(", ", Parameters.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}"))})";
}
