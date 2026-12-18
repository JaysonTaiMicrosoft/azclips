// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Globalization;
using System.Text.Json;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Environments;
using BenchmarkDotNet.Exporters;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;

namespace Benchmark.Selection;

/// <summary>One expected benchmark case. <see cref="Id"/> plus <see cref="Parameters"/> is its identity.</summary>
internal sealed record CaseListEntry(
    string Id,
    string Platform,
    string Extension,
    string Class,
    string Method,
    IReadOnlyDictionary<string, string> Parameters,
    string DisplayName,
    string FullName,
    CaseListSettings Settings);

/// <summary>The job settings BenchmarkDotNet resolved for a case, after attributes and runner overrides.</summary>
internal sealed record CaseListSettings(int WarmupCount, int IterationCount, int InvocationCount, int UnrollFactor, string OutlierMode);

/// <summary>
/// The cases a selection will run, written before anything runs. tools/Perf compares it with the
/// BenchmarkDotNet exports, so a case that failed or never ran is not mistaken for one that was not selected.
/// </summary>
internal static class CaseList
{
    internal const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions s_json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    /// <summary>Converts each class with its own config, so filters and resolved settings match the real run.</summary>
    internal static IReadOnlyList<CaseListEntry> Build(IEnumerable<Type> types, Func<Type, IConfig> configFor) =>
        types
            .SelectMany(t => BenchmarkConverter.TypeToBenchmarks(t, configFor(t)).BenchmarksCases)
            .Select(ToEntry)
            .ToArray();

    internal static void Write(string path, IReadOnlyList<CaseListEntry> cases)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, JsonSerializer.Serialize(new { schemaVersion = SchemaVersion, cases }, s_json));
    }

    private static CaseListEntry ToEntry(BenchmarkCase benchmarkCase)
    {
        var type = benchmarkCase.Descriptor.Type;
        var platform = BenchmarkCatalog.ProductOf(type);
        var extension = BenchmarkCatalog.ExtensionOf(type);
        var method = benchmarkCase.Descriptor.WorkloadMethod.Name;
        var resolver = EnvironmentResolver.Instance;
        var run = benchmarkCase.Job.Run;

        return new CaseListEntry(
            Id: $"{platform}/{extension}/{type.Name}.{method}",
            Platform: platform,
            Extension: extension,
            Class: type.Name,
            Method: method,
            Parameters: benchmarkCase.Parameters.Items.ToDictionary(
                p => p.Name,
                p => Convert.ToString(p.Value, CultureInfo.InvariantCulture) ?? "null",
                StringComparer.Ordinal),
            DisplayName: benchmarkCase.Descriptor.WorkloadMethodDisplayInfo.Trim('\''),
            FullName: FullNameProvider.GetBenchmarkName(benchmarkCase),
            Settings: new CaseListSettings(
                run.ResolveValue(RunMode.WarmupCountCharacteristic, resolver),
                run.ResolveValue(RunMode.IterationCountCharacteristic, resolver),
                checked((int)run.ResolveValue(RunMode.InvocationCountCharacteristic, resolver)),
                run.ResolveValue(RunMode.UnrollFactorCharacteristic, resolver),
                benchmarkCase.Job.Accuracy.ResolveValue(AccuracyMode.OutlierModeCharacteristic, resolver).ToString()));
    }
}
