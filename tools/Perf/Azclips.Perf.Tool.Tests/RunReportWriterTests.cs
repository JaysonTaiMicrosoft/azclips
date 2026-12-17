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
        var start = html.IndexOf($"<tr class=\"{rowClass}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, $"no <tr class=\"{rowClass}\"> row");
        return html[start..html.IndexOf("</tr>", start, StringComparison.Ordinal)];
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

        Assert.Contains("10.00 ms ± 500.0 µs", row);
        Assert.Contains("<td class=\"num\">10.00 ms</td>", row);
        Assert.Contains("<td class=\"num\">5.0%</td>", row);
        Assert.Contains("<td>Succeeded</td>", row);
    }

    [Fact]
    public void Render_FailedCase_ShowsDashesNeverZeros()
    {
        var row = RowOf(Render(Run("after", [Case("List", null, CaseOutcome.Failed)])), "failed");

        Assert.Contains("<td class=\"num\">—</td><td class=\"num\">—</td><td class=\"num\">—</td>", row);
        Assert.Contains("<td>Failed</td>", row);
        Assert.DoesNotContain("0 ns", row);
    }

    [Fact]
    public void Render_GroupsByPlatformThenExtensionWithOutcomeCounts()
    {
        var html = Render(Run("after",
        [
            Case("List", 1e7),
            Case("Get", null, CaseOutcome.Failed),
            Case("List", 1e7, extension: "Compute", @class: "VirtualMachineBenchmarks"),
            Case("List", 1e7, platform: "PS"),
        ]));

        var cli = html.IndexOf("<h2>CLI", StringComparison.Ordinal);
        var compute = html.IndexOf("<h3>Compute", StringComparison.Ordinal);
        var ps = html.IndexOf("<h2>PS", StringComparison.Ordinal);
        Assert.True(cli >= 0 && cli < compute && compute < ps, "CLI, then its Compute extension, then PS");
        Assert.Contains("<h3>Resources — 1 succeeded · 1 failed</h3>", html);
        Assert.Contains("<h2>CLI — 2 succeeded · 1 failed</h2>", html);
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
