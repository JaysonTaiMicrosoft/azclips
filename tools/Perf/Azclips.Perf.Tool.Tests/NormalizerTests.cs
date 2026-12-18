// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Bdn;
using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool.Tests;

public class NormalizerTests
{
    private const string ReportPath = "bdn/results/Benchmark.CLI.ResourceGroupBenchmarks-report-full-compressed.json";
    private const string LogPath = "bdn/Benchmark.CLI.ResourceGroupBenchmarks-20261216-190719.log";

    private static readonly RunContext s_context = new(
        "after",
        DateTimeOffset.Parse("2026-12-16T06:40:00Z", System.Globalization.CultureInfo.InvariantCulture),
        new SourceInfo("workingTree", null, new string('b', 40), true, "sha256:00", ["src/CLI/Program.cs"]),
        new BuildInfo("Release", "10.0.404", "logs/build.log"),
        new Selection("CLI", "Resources", null),
        HostExitCode: 1);

    private static CaseListEntry Entry(string method) => new(
        $"CLI/Resources/ResourceGroupBenchmarks.{method}", "CLI", "Resources", "ResourceGroupBenchmarks", method,
        new Dictionary<string, string>(), $"CLI: {method}", $"Benchmark.CLI.ResourceGroupBenchmarks.{method}",
        TestRuns.LocalSettings);

    private static RunRecord Normalize()
    {
        var cases = new CaseListDocument(1, [Entry("ListResourceGroups"), Entry("GetResourceGroup"), Entry("CreateResourceGroup")]);
        var report = BdnExportReader.Parse(BdnExportReaderTests.Sample, ReportPath);
        var machine = new EnvironmentInfo("machine-1", "Test CPU", 8, null, null, null);

        return Normalizer.Normalize(s_context, cases, [report], [LogPath, "bdn/Other-20261216-000000.log"], machine);
    }

    [Fact]
    public void Normalize_CaseWithStatistics_Succeeds()
    {
        var listed = Normalize().Cases[0];

        Assert.Equal(CaseOutcome.Succeeded, listed.Outcome);
        Assert.Null(listed.Reason);
        Assert.Equal(10500000, listed.Statistics!.Mean);
        Assert.Equal(ReportPath, listed.Export);
        Assert.Equal(LogPath, listed.Log);
        Assert.Equal(TestRuns.LocalSettings, listed.Settings);
        Assert.Equal("CLI: ListResourceGroups", listed.DisplayName);
    }

    [Fact]
    public void Normalize_CaseWithoutStatistics_Fails()
    {
        var failed = Normalize().Cases[1];

        Assert.Equal(CaseOutcome.Failed, failed.Outcome);
        Assert.Null(failed.Statistics);
        Assert.Equal("The BenchmarkDotNet export has no usable statistics for this case. See the log.", failed.Reason);
        Assert.Equal(ReportPath, failed.Export);
        Assert.Equal(LogPath, failed.Log);
    }

    [Fact]
    public void Normalize_ExpectedCaseAbsentFromTheExport_DidNotRun()
    {
        var absent = Normalize().Cases[2];

        Assert.Equal(CaseOutcome.NotRun, absent.Outcome);
        Assert.Null(absent.Statistics);
        Assert.Null(absent.Export);
        Assert.StartsWith("No result in the BenchmarkDotNet export", absent.Reason);
        Assert.Equal(LogPath, absent.Log);
    }

    [Fact]
    public void Normalize_CopiesTheContextAndMergesTheHostEnvironment()
    {
        var run = Normalize();

        Assert.Equal(RunJson.SchemaVersion, run.SchemaVersion);
        Assert.Equal("after", run.Name);
        Assert.Equal(s_context.Source, run.Source);
        Assert.Equal(s_context.Selection, run.Selection);
        Assert.Equal(1, run.HostExitCode);
        Assert.Equal(new EnvironmentInfo("machine-1", "Test CPU", 8, "Windows 11 (10.0.26300.10191)", ".NET 10.0.16 (10.0.1626.57010)", "0.13.12"), run.Environment);
    }

    [Fact]
    public void Normalize_WithoutReports_KeepsEveryExpectedCaseAsNotRun()
    {
        var cases = new CaseListDocument(1, [Entry("ListResourceGroups")]);
        var run = Normalizer.Normalize(s_context, cases, [], [], new EnvironmentInfo("m", "unknown", 1, null, null, null));

        Assert.Equal(CaseOutcome.NotRun, Assert.Single(run.Cases).Outcome);
        Assert.Null(run.Environment.Runtime);
    }

    [Theory]
    [InlineData("Benchmark.CLI.ResourceGroupBenchmarks.ListResourceGroups", "Benchmark.CLI.ResourceGroupBenchmarks")]
    [InlineData("Derived.A(P: 1, Name: \"x.y\")", "Derived")]
    public void TypeFullName_DropsTheMethodAndParameters(string fullName, string expected)
    {
        Assert.Equal(expected, Normalizer.TypeFullName(fullName));
    }
}
