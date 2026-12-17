// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Text;
using Azclips.Perf.Tool.Model;
using static Azclips.Perf.Tool.Report.HtmlParts;

namespace Azclips.Perf.Tool.Report;

/// <summary>
/// The single-run report: the comparison report's layout and conventions with one value column.
/// Expands platform → extension → benchmark → diagnostics. Failed and not-run cases show
/// <see cref="HtmlParts.Missing"/>, never a zero.
/// </summary>
internal static class RunReportWriter
{
    private const string DiagnosticsColumn = "Value";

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
            html.AppendLine($"<details open><summary><h2>{E(platform.Key)} — {E(Counts(platform.ToArray()))}</h2></summary>");
            foreach (var extension in platform.GroupBy(c => c.Extension, StringComparer.OrdinalIgnoreCase))
            {
                html.AppendLine($"<details open class=\"extension\"><summary><h3>{E(extension.Key)} — {E(Counts(extension.ToArray()))}</h3></summary>");
                AppendCases(html, extension.ToArray(), runHref);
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
    }

    private static void AppendCases(StringBuilder html, IReadOnlyList<CaseRecord> cases, string runHref)
    {
        html.AppendLine("<table><thead><tr><th>Benchmark</th><th>Mean ± SD</th><th>Median</th><th>CV</th><th>Outcome</th></tr></thead><tbody>");
        foreach (var record in cases)
        {
            var rowClass = record.Outcome == CaseOutcome.Succeeded ? "succeeded" : "failed";
            html.AppendLine(
                $"<tr class=\"{rowClass}\"><td title=\"{E(record.Key)}\">{E(record.DisplayName)}</td>" +
                $"<td class=\"num\">{E(Stat(record, Format.Measurement))}</td>" +
                $"<td class=\"num\">{E(Stat(record, s => Format.Duration(s.Median)))}</td>" +
                $"<td class=\"num\">{E(Stat(record, Format.Cv))}</td>" +
                $"<td>{E(OutcomeLabel(record.Outcome))}</td></tr>");

            html.AppendLine("<tr class=\"diagnostics\"><td colspan=\"5\"><details><summary>Diagnostics</summary>");
            AppendTableHead(html, [DiagnosticsColumn]);
            AppendFieldRows<CaseRecord>(html, DiagnosticFields, [record]);
            AppendEvidenceRow(html, [(record, runHref)]);
            html.AppendLine("</tbody></table></details></td></tr>");
        }
        html.AppendLine("</tbody></table>");
    }

    private static string Counts(IReadOnlyList<CaseRecord> cases)
    {
        var parts = new List<string> { $"{cases.Count(c => c.Outcome == CaseOutcome.Succeeded)} succeeded" };
        var failed = cases.Count(c => c.Outcome == CaseOutcome.Failed);
        if (failed > 0)
        {
            parts.Add($"{failed} failed");
        }
        var notRun = cases.Count(c => c.Outcome == CaseOutcome.NotRun);
        if (notRun > 0)
        {
            parts.Add($"{notRun} not run");
        }
        return string.Join(" · ", parts);
    }

    private static string OutcomeLabel(CaseOutcome outcome) => outcome switch
    {
        CaseOutcome.Succeeded => "Succeeded",
        CaseOutcome.Failed => "Failed",
        CaseOutcome.NotRun => "Not run",
        _ => outcome.ToString(),
    };
}
