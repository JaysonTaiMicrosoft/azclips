// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using Perfolizer.Mathematics.OutlierDetection;

namespace Benchmark.Tests;

public class BenchmarkConfigFactoryTests
{
    private static Job FirstJob(Type type, MeasurementCounts? countsOverride) =>
        BenchmarkConverter.TypeToBenchmarks(type, BenchmarkConfigFactory.Create(type, Path.GetTempPath(), countsOverride, filter: null))
            .BenchmarksCases.First().Job;

    [Theory]
    [InlineData(typeof(CLI.ResourceGroupBenchmarks), 5000, 5000)]
    [InlineData(typeof(PS.ResourceGroupBenchmarks), 5000, 5000)]
    [InlineData(typeof(CLI.FederatedIdentityCredentialBenchmarks), 1000, 1000)]
    [InlineData(typeof(PS.FederatedIdentityCredentialBenchmarks), 1000, 1000)]
    public void Create_WithoutOverride_KeepsEachClassDeclaredCounts(Type type, int warmup, int iterations)
    {
        var job = FirstJob(type, countsOverride: null);

        Assert.Equal(warmup, job.Run.WarmupCount);
        Assert.Equal(iterations, job.Run.IterationCount);
    }

    [Theory]
    [InlineData(typeof(CLI.ResourceGroupBenchmarks))]
    [InlineData(typeof(PS.FederatedIdentityCredentialBenchmarks))]
    public void Create_WithOverride_ReplacesTheDeclaredCounts(Type type)
    {
        var job = FirstJob(type, new MeasurementCounts(10, 12));

        Assert.Equal(10, job.Run.WarmupCount);
        Assert.Equal(12, job.Run.IterationCount);
    }

    [Fact]
    public void Create_KeepsInvocationOutlierAndBuildSettings()
    {
        var job = FirstJob(typeof(CLI.ResourceGroupBenchmarks), new MeasurementCounts(10, 10));

        Assert.Equal(1, job.Run.InvocationCount);
        Assert.Equal(1, job.Run.UnrollFactor);
        Assert.Equal(OutlierMode.RemoveAll, job.Accuracy.OutlierMode);
        Assert.Contains(job.Infrastructure.Arguments, a => a.TextRepresentation == "/p:ImportDirectoryBuildTargets=true");
    }

    [Fact]
    public void Create_ForStartup_IgnoresTheOverrideAndKeepsItsOwnJob()
    {
        var job = FirstJob(typeof(Startup.CliWarmStartupBenchmarks), new MeasurementCounts(1, 1));

        Assert.Equal(10, job.Run.WarmupCount);
        Assert.Equal(100, job.Run.IterationCount);
    }
}
