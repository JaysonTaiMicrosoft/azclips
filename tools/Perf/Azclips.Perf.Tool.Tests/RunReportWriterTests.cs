// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Model;
using Azclips.Perf.Tool.Report;
using static Azclips.Perf.Tool.Tests.TestRuns;

namespace Azclips.Perf.Tool.Tests;

public class RunReportWriterTests
{
    private static string Render(RunRecord run) => RunReportWriter.Render(run, "../runs/after/");

    private static string RowOf(string html, string rowClass)
    {
        var start = html.IndexOf($"<details class=\"case {rowClass}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, $"no {rowClass} case row");
        return html[start..html.IndexOf("</details>", start, StringComparison.Ordinal)];
    }

    [Fact]
    public void Headline_CountsSucceededOfExpectedCases()
    {
        var html = Render(Run("after", [Case("List", 1e7), Case("Get", null, CaseOutcome.Failed)]));

        Assert.Contains("1 of 2 expected cases succeeded.", html);
    }

    [Fact]
    public void Headline_WithoutSuccesses_SaysSo()
    {
        Assert.Equal("No successful benchmarks.", RunReportWriter.Headline(Run("after", [Case("List", null, CaseOutcome.NotRun)])));
        Assert.Equal("No successful benchmarks.", RunReportWriter.Headline(Run("after", [])));
    }

    [Fact]
    public void Render_SucceededCase_ShowsMeanMedianAndCv()
    {
        var row = RowOf(Render(Run("after", [Case("List", 10_000_000)])), "succeeded");

        Assert.Contains("<span class=\"num\">10.00 ms<span class=\"sd\">± 500.0 µs</span></span>", row);
        Assert.Contains("<span class=\"num\">10.00 ms</span>", row);
        Assert.Contains("<span class=\"num\">5.0%</span>", row);
        Assert.Contains("<dt>Outcome</dt><dd>Succeeded</dd>", row);
    }

    [Fact]
    public void Render_FailedCase_ShowsDashesNeverZeros()
    {
        var row = RowOf(Render(Run("after", [Case("List", null, CaseOutcome.Failed)])), "failed");

        Assert.Contains("<span class=\"num\">—</span><span class=\"num\">—</span><span class=\"num\">—</span>", row);
        Assert.Contains("<span class=\"outcome\">Failed</span>", row);
        Assert.DoesNotContain("<rect", row);
        Assert.DoesNotContain("0 ns", row);
    }

    [Fact]
    public void Render_GroupsByPlatformThenExtension()
    {
        var html = Render(Run("after",
        [
            Case("List", 1e7),
            Case("Get", null, CaseOutcome.Failed),
            Case("List", 1e7, extension: "Compute", @class: "VirtualMachineBenchmarks"),
            Case("List", 1e7, platform: "PS"),
        ]));

        var cli = html.IndexOf("<h2>CLI</h2>", StringComparison.Ordinal);
        var compute = html.IndexOf("<h3>Compute</h3>", StringComparison.Ordinal);
        var resources = html.IndexOf("<h3>Resources</h3>", StringComparison.Ordinal);
        var ps = html.IndexOf("<h2>PS</h2>", StringComparison.Ordinal);
        Assert.True(cli >= 0 && cli < compute && compute < resources && resources < ps, "CLI, then its extensions in order, then PS");
    }

    [Fact]
    public void Render_ListsCasesSlowestFirstThenCasesWithoutStatistics()
    {
        var html = Render(Run("after",
        [
            Case("Get", 2e6),
            Case("Delete", null, CaseOutcome.Failed),
            Case("List", 9e6),
            Case("Create", null, CaseOutcome.NotRun),
        ]));

        // Cases without statistics keep the report's class/method order after the measured ones.
        var order = new[] { "List", "Get", "Create", "Delete" }
            .Select(method => html.IndexOf($"<span class=\"name\" title=\"CLI/Resources/ResourceGroupBenchmarks.{method}\">{method}</span>", StringComparison.Ordinal))
            .ToArray();
        Assert.All(order, index => Assert.True(index >= 0, "each case is listed under its name without the platform prefix"));
        Assert.Equal(order.Order(), order);
        Assert.Contains("<span class=\"outcome\">Not run</span>", html);
    }

    [Fact]
    public void Render_ExtensionWithoutStatistics_HasNoAxis()
    {
        var html = Render(Run("after", [Case("List", null, CaseOutcome.Failed)]));

        Assert.DoesNotContain("class=\"axis\"", html);
        Assert.DoesNotContain("class=\"key\"", html);
        Assert.Contains("<span class=\"outcome\">Failed</span>", html);
    }
    [Fact]
    public void Render_ShowsRunDetailsCoverageAndEvidenceLinks()
    {
        var html = Render(Run("after", [Case("List", 1e7), Case("Get", null, CaseOutcome.NotRun)]));

        Assert.Contains("<tr><th>Host exit code</th><td>0</td></tr>", html);
        Assert.Contains("<tr><td>Not run</td><td class=\"num\">1</td></tr>", html);
        Assert.Contains("Only selected cases are recorded.", html);
        Assert.Contains("href=\"../runs/after/bdn/results/Benchmark.CLI.ResourceGroupBenchmarks-report-full-compressed.json\"", html);
        Assert.Contains("href=\"../runs/after/bdn/Benchmark.CLI.ResourceGroupBenchmarks-20261216-000000.log\"", html);
    }

    [Fact]
    public void Render_EncodesUntrustedText()
    {
        var html = Render(Run("<b>after</b>", [Case("List", 1e7) with { DisplayName = "<script>x</script>" }]));

        Assert.DoesNotContain("<script>x</script>", html);
        Assert.Contains("&lt;script&gt;x&lt;/script&gt;", html);
        Assert.Contains("&lt;b&gt;after&lt;/b&gt;", html);
    }
}
