// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Reflection;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Exporters;
using BenchmarkDotNet.Exporters.Json;
using BenchmarkDotNet.Filters;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Reports;
using Perfolizer.Horology;

namespace Benchmark;

/// <summary>Warmup and measured iteration counts for one benchmark class.</summary>
internal sealed record MeasurementCounts(int WarmupCount, int IterationCount);

/// <summary>Builds the BenchmarkDotNet configuration for one benchmark class.</summary>
internal static class BenchmarkConfigFactory
{
    /// <param name="benchmarkType">The class to run. Its <see cref="MeasurementCountsAttribute"/>, if any, sets the counts.</param>
    /// <param name="artifactsPath">Where BenchmarkDotNet writes logs and exports.</param>
    /// <param name="countsOverride">Replaces the class's declared counts. Ignored for classes without the attribute (startup).</param>
    /// <param name="filter">Restricts which cases run, or <see langword="null"/> for all.</param>
    internal static IConfig Create(Type benchmarkType, string artifactsPath, MeasurementCounts? countsOverride, IFilter? filter)
    {
        // BenchmarkDotNet's generated project turns off Directory.Build.targets, so it would miss the
        // repository's cryptography pins and restore versions the NuGet feed won't serve anonymously.
        var job = Job.Default.WithArguments([new MsBuildArgument("/p:ImportDirectoryBuildTargets=true")]);

        if (ResolveCounts(benchmarkType, countsOverride) is { } counts)
        {
            job = job.WithWarmupCount(counts.WarmupCount).WithIterationCount(counts.IterationCount);
        }

        var config = ManualConfig.CreateEmpty()
            .AddColumnProvider(DefaultColumnProviders.Instance)
            .AddColumn(StatisticColumn.Mean)
            .AddColumn(StatisticColumn.StdDev)
            .AddColumn(StatisticColumn.Median)
            .AddExporter(JsonExporter.FullCompressed)
            .AddExporter(MarkdownExporter.GitHub)
            .AddLogger(BenchmarkDotNet.Loggers.ConsoleLogger.Default)
            .AddAnalyser(BenchmarkDotNet.Analysers.EnvironmentAnalyser.Default)
            .WithArtifactsPath(artifactsPath)
            .WithSummaryStyle(SummaryStyle.Default
                .WithMaxParameterColumnWidth(50)
                .WithTimeUnit(TimeUnit.Second))
            .WithOptions(ConfigOptions.DisableOptimizationsValidator)
            .AddJob(job.AsMutator());

        return filter is null ? config : config.AddFilter(filter);
    }

    /// <summary>
    /// The counts a class runs with: <paramref name="countsOverride"/> when given, otherwise its
    /// <see cref="MeasurementCountsAttribute"/>. <see langword="null"/> for classes without the
    /// attribute, which keep the jobs their own attributes define.
    /// </summary>
    internal static MeasurementCounts? ResolveCounts(Type benchmarkType, MeasurementCounts? countsOverride)
    {
        var declared = benchmarkType.GetCustomAttribute<MeasurementCountsAttribute>(inherit: true);
        if (declared is null)
        {
            return null;
        }

        return countsOverride ?? new MeasurementCounts(declared.WarmupCount, declared.IterationCount);
    }
}
