// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Bdn;

namespace Azclips.Perf.Tool.Tests;

public class BdnExportReaderTests
{
    internal const string Sample = """
        {
          "Title": "Benchmark.CLI.ResourceGroupBenchmarks-20261216-190719",
          "HostEnvironmentInfo": {
            "BenchmarkDotNetVersion": "0.13.12",
            "OsVersion": "Windows 11 (10.0.26300.10191)",
            "ProcessorName": "Unknown processor",
            "RuntimeVersion": ".NET 10.0.16 (10.0.1626.57010)"
          },
          "Benchmarks": [
            {
              "FullName": "Benchmark.CLI.ResourceGroupBenchmarks.ListResourceGroups",
              "Method": "ListResourceGroups",
              "Statistics": {
                "N": 10, "Min": 9000000, "Median": 10000000, "Mean": 10500000, "Max": 12000000,
                "StandardDeviation": 500000,
                "ConfidenceInterval": { "Level": 12, "Lower": 10000000, "Upper": 11000000 }
              },
              "Memory": { "BytesAllocatedPerOperation": 812345 }
            },
            {
              "FullName": "Benchmark.CLI.ResourceGroupBenchmarks.GetResourceGroup",
              "Method": "GetResourceGroup",
              "Statistics": null,
              "Memory": { "BytesAllocatedPerOperation": null }
            }
          ]
        }
        """;

    [Fact]
    public void Parse_ReadsHostAndStatistics()
    {
        var report = BdnExportReader.Parse(Sample, "bdn/results/x.json");

        Assert.Equal("bdn/results/x.json", report.RelativePath);
        Assert.Equal(new BdnHost("0.13.12", "Windows 11 (10.0.26300.10191)", ".NET 10.0.16 (10.0.1626.57010)"), report.Host);
        var listed = report.Benchmarks[0];
        Assert.Equal("Benchmark.CLI.ResourceGroupBenchmarks.ListResourceGroups", listed.FullName);
        Assert.Equal(new Model.CaseStatistics(10, 10500000, 10000000, 500000, 9000000, 12000000, 10000000, 11000000, 812345), listed.Statistics);
    }

    [Fact]
    public void Parse_KeepsABenchmarkWithoutStatistics()
    {
        var failed = BdnExportReader.Parse(Sample, "x.json").Benchmarks[1];

        Assert.Equal("Benchmark.CLI.ResourceGroupBenchmarks.GetResourceGroup", failed.FullName);
        Assert.Null(failed.Statistics);
    }

    [Theory]
    [InlineData("""{ "N": 10, "Min": 1, "Median": 1, "Mean": 0, "Max": 1, "StandardDeviation": 0 }""")]
    [InlineData("""{ "N": 10, "Min": 1, "Median": 1, "Max": 1, "StandardDeviation": 0 }""")]
    public void Parse_TreatsZeroOrMissingMeanAsNoStatistics(string statistics)
    {
        var json = $$"""{ "Benchmarks": [ { "FullName": "A.B", "Statistics": {{statistics}} } ] }""";

        Assert.Null(BdnExportReader.Parse(json, "x.json").Benchmarks.Single().Statistics);
    }

    [Fact]
    public void ReadAll_ReadsEveryFullReportUnderResults()
    {
        var run = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var results = Directory.CreateDirectory(Path.Combine(run, "bdn", "results")).FullName;
            File.WriteAllText(Path.Combine(results, "Benchmark.CLI.ResourceGroupBenchmarks-report-full-compressed.json"), Sample);
            File.WriteAllText(Path.Combine(results, "Benchmark.CLI.ResourceGroupBenchmarks-report-github.md"), "ignored");

            var report = Assert.Single(BdnExportReader.ReadAll(Path.Combine(run, "bdn"), run));

            Assert.Equal("bdn/results/Benchmark.CLI.ResourceGroupBenchmarks-report-full-compressed.json", report.RelativePath);
        }
        finally
        {
            Directory.Delete(run, recursive: true);
        }
    }

    [Fact]
    public void ReadAll_WithoutResults_IsEmpty()
    {
        Assert.Empty(BdnExportReader.ReadAll(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), Path.GetTempPath()));
    }
}
