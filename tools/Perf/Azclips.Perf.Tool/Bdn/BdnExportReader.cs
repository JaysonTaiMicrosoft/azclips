// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Text.Json;
using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool.Bdn;

internal sealed record BdnHost(string? BenchmarkDotNetVersion, string? OsVersion, string? RuntimeVersion);

/// <param name="Statistics"><see langword="null"/> when the export has no usable statistics (the case failed).</param>
internal sealed record BdnBenchmark(string FullName, CaseStatistics? Statistics);

/// <param name="RelativePath">The report's path relative to the run directory, with '/' separators.</param>
internal sealed record BdnReport(string RelativePath, BdnHost Host, IReadOnlyList<BdnBenchmark> Benchmarks);

/// <summary>Reads BenchmarkDotNet's full JSON exports (<c>results/*-report-full-compressed.json</c>).</summary>
internal static class BdnExportReader
{
    internal const string ReportSuffix = "-report-full-compressed.json";

    internal static IReadOnlyList<BdnReport> ReadAll(string bdnRoot, string runRoot)
    {
        var results = Path.Combine(bdnRoot, "results");
        if (!Directory.Exists(results))
        {
            return [];
        }

        return Directory.EnumerateFiles(results, "*" + ReportSuffix)
            .Order(StringComparer.Ordinal)
            .Select(path => Parse(File.ReadAllText(path), ToRelative(runRoot, path)))
            .ToArray();
    }

    internal static BdnReport Parse(string json, string relativePath)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var host = root.TryGetProperty("HostEnvironmentInfo", out var info) && info.ValueKind == JsonValueKind.Object
            ? new BdnHost(String(info, "BenchmarkDotNetVersion"), String(info, "OsVersion"), String(info, "RuntimeVersion"))
            : new BdnHost(null, null, null);

        var benchmarks = new List<BdnBenchmark>();
        if (root.TryGetProperty("Benchmarks", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var benchmark in list.EnumerateArray())
            {
                if (String(benchmark, "FullName") is { } fullName)
                {
                    benchmarks.Add(new BdnBenchmark(fullName, ReadStatistics(benchmark)));
                }
            }
        }

        return new BdnReport(relativePath, host, benchmarks);
    }

    internal static string ToRelative(string root, string path) =>
        Path.GetRelativePath(root, path).Replace('\\', '/');

    private static CaseStatistics? ReadStatistics(JsonElement benchmark)
    {
        if (!benchmark.TryGetProperty("Statistics", out var s) || s.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (Number(s, "N") is not { } n || Number(s, "Mean") is not { } mean || Number(s, "Median") is not { } median
            || Number(s, "StandardDeviation") is not { } stdDev || Number(s, "Min") is not { } min || Number(s, "Max") is not { } max
            || mean <= 0)
        {
            return null;
        }

        double? lower = null, upper = null;
        if (s.TryGetProperty("ConfidenceInterval", out var ci) && ci.ValueKind == JsonValueKind.Object)
        {
            lower = Number(ci, "Lower");
            upper = Number(ci, "Upper");
        }

        var allocated = benchmark.TryGetProperty("Memory", out var memory) && memory.ValueKind == JsonValueKind.Object
            ? Number(memory, "BytesAllocatedPerOperation")
            : null;

        return new CaseStatistics((int)n, mean, median, stdDev, min, max, lower, upper, allocated);
    }

    private static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static double? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.GetDouble() is var number && double.IsFinite(number)
            ? number
            : null;
}
