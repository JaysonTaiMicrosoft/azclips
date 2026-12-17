// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Text;
using Azclips.Perf.Tool.Model;
using static Azclips.Perf.Tool.Report.HtmlParts;

namespace Azclips.Perf.Tool.Report;

/// <summary>
/// The single-run report: the comparison report's layout and conventions with one value column.
/// Expands platform → extension → case → diagnostics. Each extension lists its cases slowest
/// first with a <see cref="RangeChart"/> glyph. Failed and not-run cases show
/// <see cref="HtmlParts.Missing"/>, never a zero.
/// </summary>
internal static class RunReportWriter
{
    internal static string Render(RunRecord run, string runHref)
    {
        var html = Begin(run.Name, run.Name);
        html.AppendLine($"<p class=\"headline\">{E(Headline(run))}</p>");

        html.Append("<h2>Run</h2>");
        AppendTableHead(html, [run.Name]);
        AppendFieldRows<RunRecord>(html, RunFields, [run]);
        html.AppendLine("</tbody></table>");

        AppendCoverage(html, run);

        var ordered = run.Cases
            .OrderBy(c => c.Platform, StringComparer.Ordinal)
            .ThenBy(c => c.Extension, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.Class, StringComparer.Ordinal)
            .ThenBy(c => c.Method, StringComparer.Ordinal)
            .ThenBy(c => c.Key, StringComparer.Ordinal);
        foreach (var platform in ordered.GroupBy(c => c.Platform, StringComparer.Ordinal))
        {
            html.AppendLine($"<details open><summary><h2>{E(platform.Key)}</h2></summary>");
            foreach (var extension in platform.GroupBy(c => c.Extension, StringComparer.OrdinalIgnoreCase))
            {
                var cases = extension.ToArray();
                html.AppendLine($"<details open class=\"extension\"><summary><h3>{E(extension.Key)}</h3></summary>");
                AppendCases(html, cases, runHref);
                html.AppendLine("</details>");
            }
            html.AppendLine("</details>");
        }

        return End(html);
    }

    internal static string Headline(RunRecord run)
    {
        var succeeded = run.Cases.Count(c => c.Outcome == CaseOutcome.Succeeded);
        return succeeded == 0
            ? "No successful benchmarks."
            : $"{succeeded} of {Plural(run.Cases.Count, "expected case")} succeeded.";
    }

    private static void AppendCoverage(StringBuilder html, RunRecord run)
    {
        html.AppendLine("<h2>Coverage</h2><table><thead><tr><th>Outcome</th><th>Cases</th></tr></thead><tbody>");
        foreach (var outcome in Enum.GetValues<CaseOutcome>())
        {
            html.AppendLine($"<tr><td>{E(OutcomeLabel(outcome))}</td><td class=\"num\">{run.Cases.Count(c => c.Outcome == outcome)}</td></tr>");
        }
        html.AppendLine("</tbody></table>")
            .AppendLine("<p>Only selected cases are recorded.</p>");
        if (run.Cases.Any(c => c.Statistics is not null))
        {
            html.AppendLine("<p class=\"key\"><i class=\"k-bar\"></i>mean <i class=\"k-whisker\"></i>min–max <i class=\"k-median\"></i>median · slowest first · hover a range for its numbers, click a row for diagnostics</p>");
        }
    }

    /// <summary>
    /// One row per case, slowest first, then cases without statistics. Each row is a summary
    /// that expands to the case's diagnostics; the header carries the shared range axis.
    /// </summary>
    private static void AppendCases(StringBuilder html, IReadOnlyList<CaseRecord> cases, string runHref)
    {
        var rows = cases
            .Where(c => c.Statistics is not null)
            .OrderByDescending(c => c.Statistics!.Mean)
            .ThenBy(c => c.Key, StringComparer.Ordinal)
            .Concat(cases.Where(c => c.Statistics is null))
            .ToArray();
        var scale = RangeChart.Scale(rows);

        html.AppendLine("<div class=\"cases\"><div class=\"case-row case-head\"><span>Benchmark</span>" +
            (scale is null ? "<span></span>" : RangeChart.Axis(scale)) +
            "<span class=\"num\">Mean ± SD</span><span class=\"num\">Median</span><span class=\"num\">CV</span><span></span></div>");
        foreach (var record in rows)
        {
            var rowClass = record.Outcome == CaseOutcome.Succeeded ? "succeeded" : "failed";
            var meanSd = record.Statistics is { } s
                ? $"{E(Format.Duration(s.Mean))}<span class=\"sd\">± {E(Format.Duration(s.StdDev))}</span>"
                : E(Missing);
            html.AppendLine(
                $"<details class=\"case {rowClass}\"><summary class=\"case-row\">" +
                $"<span class=\"name\" title=\"{E(record.Key)}\">{E(ShortName(record.DisplayName, record.Platform))}</span>" +
                RangeChart.Glyph(record, scale) +
                $"<span class=\"num\">{meanSd}</span>" +
                $"<span class=\"num\">{E(Stat(record, s => Format.Duration(s.Median)))}</span>" +
                $"<span class=\"num\">{E(Stat(record, Format.Cv))}</span>" +
                "<span class=\"chevron\">›</span></summary><dl class=\"diagnostics\">" +
                string.Concat(DiagnosticFields.Select(f => $"<div><dt>{E(f.Label)}</dt><dd>{E(f.Value(record))}</dd></div>")) +
                $"<div><dt>Evidence</dt><dd>{Links(record, runHref)}</dd></div></dl></details>");
        }
        html.AppendLine("</div>");
    }

    internal static string OutcomeLabel(CaseOutcome outcome) => outcome switch
    {
        CaseOutcome.Succeeded => "Succeeded",
        CaseOutcome.Failed => "Failed",
        CaseOutcome.NotRun => "Not run",
        _ => outcome.ToString(),
    };
}
