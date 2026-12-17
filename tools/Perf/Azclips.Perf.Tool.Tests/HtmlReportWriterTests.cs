// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Comparison;
using Azclips.Perf.Tool.Model;
using Azclips.Perf.Tool.Report;
using static Azclips.Perf.Tool.Tests.TestRuns;

namespace Azclips.Perf.Tool.Tests;

public class HtmlReportWriterTests
{
    private static string Render(RunRecord before, RunRecord after) =>
        HtmlReportWriter.Render(before, after, CaseComparer.Compare(before, after), "../runs/before/", "../runs/after/");

    [Fact]
    public void Render_NothingCompared_SaysSo()
    {
        var html = Render(Run("before", [Case("List", 1e7)]), Run("after", []));

        Assert.Contains("No comparable benchmarks.", html);
    }

    [Fact]
    public void Render_Regression_ShowsDeltaPercentAndVerdict()
    {
        var html = Render(Run("before", [Case("List", 10_000_000)]), Run("after", [Case("List", 12_000_000)]));

        Assert.Contains("1 case compared: 1 regression, 0 improvements, 0 unchanged (±15% threshold).", html);
        Assert.Contains("+2.00 ms", html);
        Assert.Contains("+20.0%", html);
        Assert.Contains(">Regression<", html);
        Assert.Contains("Conclusions apply only to the 1 compared case.", html);
    }

    [Fact]
    public void Render_UnmatchedCase_NeverShowsAZeroDelta()
    {
        var html = Render(
            Run("before", [Case("List", 10_000_000), Case("Get", 10_000_000)]),
            Run("after", [Case("List", 11_000_000)], selection: new Selection(null, null, "List")));

        var start = html.IndexOf("<details class=\"case unmatched\"", StringComparison.Ordinal);
        var row = html[start..html.IndexOf("</details>", start, StringComparison.Ordinal)];
        Assert.Contains("<p><b>Before only — not selected</b></p>", row);
        Assert.Contains("<span class=\"num\">—</span><span class=\"num\"><span class=\"chip status\">Before only</span></span>", row);
        Assert.DoesNotContain("+0", row);
    }

    [Fact]
    public void Render_OrdersWorstRegressionFirstThenRowsWithoutADelta()
    {
        var html = Render(
            Run("before", [Case("Faster", 10e6), Case("Same", 10e6), Case("Slower", 10e6), Case("Broken", 10e6)]),
            Run("after", [Case("Faster", 7e6), Case("Same", 10e6), Case("Slower", 13e6), Case("Broken", null, CaseOutcome.Failed)]));

        var order = new[] { "Slower", "Same", "Faster", "Broken" }
            .Select(method => html.IndexOf($">{method}</span>", StringComparison.Ordinal))
            .ToArray();
        Assert.All(order, index => Assert.True(index >= 0, "each case is listed under its name without the platform prefix"));
        Assert.Equal(order.Order(), order);
        Assert.Contains("<span class=\"chip regression\" title=\"+3.00 ms\">+30.0%</span>", html);
        Assert.Contains("<span class=\"chip improvement\" title=\"−3.00 ms\">-30.0%</span>", html);
    }

    [Fact]
    public void Render_GroupsByPlatformThenExtension()
    {
        var cases = new[] { Case("List", 1e7), Case("List", 1e7, platform: "PS"), Case("List", 1e7, extension: "Compute", @class: "VirtualMachineBenchmarks") };

        var html = Render(Run("before", cases), Run("after", cases));

        var cli = html.IndexOf("<h2>CLI</h2>", StringComparison.Ordinal);
        var compute = html.IndexOf("<h3>Compute</h3>", StringComparison.Ordinal);
        var resources = html.IndexOf("<h3>Resources</h3>", StringComparison.Ordinal);
        var ps = html.IndexOf("<h2>PS</h2>", StringComparison.Ordinal);
        Assert.True(cli >= 0 && cli < compute && compute < resources && resources < ps, "CLI, then its extensions in order, then PS");
    }

    [Fact]
    public void Render_LinksEachSidesExportAndLog()
    {
        var html = Render(Run("before", [Case("List", 1e7)]), Run("after", [Case("List", 1e7)]));

        Assert.Contains("href=\"../runs/before/bdn/results/Benchmark.CLI.ResourceGroupBenchmarks-report-full-compressed.json\"", html);
        Assert.Contains("href=\"../runs/after/bdn/Benchmark.CLI.ResourceGroupBenchmarks-20261216-000000.log\"", html);
    }

    [Fact]
    public void Render_ShowsBannersForIncompatibleRunsAndWarnings()
    {
        var html = Render(
            Run("before", [Case("List", 1e7)], machine: "m1", runtime: ".NET 10.0.1"),
            Run("after", [Case("List", 1e7)], machine: "m2", runtime: ".NET 10.0.2"));

        Assert.Contains("Not comparable: Machine differs: m1 vs m2", html);
        Assert.Contains("Runtime differs: .NET 10.0.1 vs .NET 10.0.2", html);
        Assert.Contains("No comparable benchmarks.", html);
    }

    [Fact]
    public void Render_EncodesUntrustedText()
    {
        var html = Render(Run("<b>before</b>", [Case("List", 1e7) with { DisplayName = "<script>x</script>" }]), Run("after", []));

        Assert.DoesNotContain("<script>x</script>", html);
        Assert.Contains("&lt;script&gt;x&lt;/script&gt;", html);
        Assert.Contains("&lt;b&gt;before&lt;/b&gt;", html);
    }

    [Theory]
    [InlineData(1_500_000_000, "1.50 s")]
    [InlineData(12_345_678, "12.35 ms")]
    [InlineData(4_500, "4.5 µs")]
    [InlineData(12, "12 ns")]
    public void Duration_PicksAUnit(double nanoseconds, string expected)
    {
        Assert.Equal(expected, Format.Duration(nanoseconds));
    }
}
