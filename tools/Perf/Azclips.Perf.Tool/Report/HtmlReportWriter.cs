// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Globalization;
using System.Text;
using Azclips.Perf.Tool.Comparison;
using Azclips.Perf.Tool.Model;
using static Azclips.Perf.Tool.Report.HtmlParts;

namespace Azclips.Perf.Tool.Report;

/// <summary>
/// The comparison report: a self-contained HTML file with inline CSS, native &lt;details&gt;, no scripts
/// or external assets. Expands platform → extension → benchmark → diagnostics. There is deliberately
/// no summed suite score.
/// </summary>
internal static class HtmlReportWriter
{
    internal static string Render(RunRecord before, RunRecord after, ComparisonResult result, string beforeHref, string afterHref)
    {
        var html = Begin($"{before.Name} vs {after.Name}", $"{before.Name} → {after.Name}");
        html.AppendLine($"<p class=\"headline\">{E(Headline(result))}</p>");

        foreach (var issue in result.RunIncompatibilities)
        {
            html.AppendLine($"<p class=\"banner incompatible\">Not comparable: {E(issue)}</p>");
        }
        foreach (var warning in result.Warnings)
        {
            html.AppendLine($"<p class=\"banner warning\">{E(warning)}</p>");
        }

        html.Append("<h2>Runs</h2>");
        AppendTableHead(html, ["Before", "After"]);
        AppendFieldRows<RunRecord>(html, RunFields, [before, after]);
        html.AppendLine("</tbody></table>");

        AppendCoverage(html, result);

        foreach (var platform in result.Rows.GroupBy(r => r.Platform, StringComparer.Ordinal))
        {
            html.AppendLine($"<details open><summary><h2>{E(platform.Key)} — {E(Counts(platform.ToArray()))}</h2></summary>");
            foreach (var extension in platform.GroupBy(r => r.Extension, StringComparer.OrdinalIgnoreCase))
            {
                html.AppendLine($"<details open class=\"extension\"><summary><h3>{E(extension.Key)} — {E(Counts(extension.ToArray()))}</h3></summary>");
                AppendCases(html, extension.ToArray(), beforeHref, afterHref);
                html.AppendLine("</details>");
            }
            html.AppendLine("</details>");
        }

        return End(html);
    }

    internal static string Headline(ComparisonResult result)
    {
        var compared = result.Rows.Where(r => r.Status == CaseStatus.Compared).ToArray();
        if (compared.Length == 0)
        {
            return "No comparable benchmarks.";
        }

        int Count(Verdict verdict) => compared.Count(r => r.Verdict == verdict);
        return $"{Plural(compared.Length, "case")} compared: {Plural(Count(Verdict.Regression), "regression")}, " +
               $"{Plural(Count(Verdict.Improvement), "improvement")}, {Count(Verdict.Unchanged)} unchanged " +
               $"(±{CaseComparer.ThresholdPercent.ToString("0", CultureInfo.InvariantCulture)}% threshold).";
    }

    private static void AppendCoverage(StringBuilder html, ComparisonResult result)
    {
        html.AppendLine("<h2>Coverage</h2><table><thead><tr><th>Status</th><th>Cases</th></tr></thead><tbody>");
        foreach (var status in Enum.GetValues<CaseStatus>())
        {
            var count = result.Rows.Count(r => r.Status == status);
            if (count > 0 || status == CaseStatus.Compared)
            {
                html.AppendLine($"<tr><td>{E(StatusLabel(status))}</td><td class=\"num\">{count}</td></tr>");
            }
        }
        html.AppendLine("</tbody></table>")
            .AppendLine($"<p>Conclusions apply only to the {result.ComparedCount} compared case{(result.ComparedCount == 1 ? "" : "s")}.</p>");
    }

    private static void AppendCases(StringBuilder html, IReadOnlyList<ComparisonRow> rows, string beforeHref, string afterHref)
    {
        html.AppendLine("<table><thead><tr><th>Benchmark</th><th>Before</th><th>After</th><th>Δ</th><th>Δ%</th>" +
                        "<th>CV before</th><th>CV after</th><th>Result</th></tr></thead><tbody>");
        foreach (var row in rows)
        {
            html.AppendLine(
                $"<tr class=\"{CssClass(row)}\"><td title=\"{E(row.Key)}\">{E(row.DisplayName)}</td>" +
                $"<td class=\"num\">{E(Stat(row.Before, Format.Measurement))}</td>" +
                $"<td class=\"num\">{E(Stat(row.After, Format.Measurement))}</td>" +
                $"<td class=\"num\">{E(row.DeltaNs is { } delta ? Format.SignedDuration(delta) : Missing)}</td>" +
                $"<td class=\"num\">{E(row.DeltaPercent is { } percent ? Format.Percent(percent) : Missing)}</td>" +
                $"<td class=\"num\">{E(Stat(row.Before, Format.Cv))}</td>" +
                $"<td class=\"num\">{E(Stat(row.After, Format.Cv))}</td>" +
                $"<td>{E(Label(row))}</td></tr>");
            AppendDiagnostics(html, row, beforeHref, afterHref);
        }
        html.AppendLine("</tbody></table>");
    }

    private static void AppendDiagnostics(StringBuilder html, ComparisonRow row, string beforeHref, string afterHref)
    {
        html.AppendLine("<tr class=\"diagnostics\"><td colspan=\"8\"><details><summary>Diagnostics</summary>");
        if (row.Notes.Count > 0)
        {
            html.AppendLine("<ul>");
            foreach (var note in row.Notes)
            {
                html.AppendLine($"<li>{E(note)}</li>");
            }
            html.AppendLine("</ul>");
        }

        AppendTableHead(html, ["Before", "After"]);
        AppendFieldRows<CaseRecord>(html, DiagnosticFields, [row.Before, row.After]);
        AppendEvidenceRow(html, [(row.Before, beforeHref), (row.After, afterHref)]);
        html.AppendLine("</tbody></table></details></td></tr>");
    }

    private static string Label(ComparisonRow row) =>
        row.Status == CaseStatus.Compared ? row.Verdict!.Value.ToString() : StatusLabel(row.Status);

    private static string StatusLabel(CaseStatus status) => status switch
    {
        CaseStatus.Compared => "Compared",
        CaseStatus.Incompatible => "Incompatible",
        CaseStatus.Failed => "Failed",
        CaseStatus.BeforeOnlyNotSelected => "Before only — not selected",
        CaseStatus.BeforeOnlyMissing => "Before only — missing in after",
        CaseStatus.AfterOnlyNotSelected => "After only — not selected",
        CaseStatus.AfterOnlyMissing => "After only — missing in before",
        _ => status.ToString(),
    };

    private static string CssClass(ComparisonRow row) => row.Status switch
    {
        CaseStatus.Compared => row.Verdict!.Value.ToString().ToLowerInvariant(),
        CaseStatus.Incompatible => "incompatible",
        CaseStatus.Failed => "failed",
        _ => "unmatched",
    };

    private static string Counts(IReadOnlyList<ComparisonRow> rows)
    {
        var parts = new List<string> { $"{rows.Count(r => r.Status == CaseStatus.Compared)} compared" };
        Add(rows.Count(r => r.Verdict == Verdict.Regression), "regression");
        Add(rows.Count(r => r.Verdict == Verdict.Improvement), "improvement");
        AddRaw(rows.Count(r => r.Verdict == Verdict.Unchanged), "unchanged");
        AddRaw(rows.Count(r => r.Status == CaseStatus.Incompatible), "incompatible");
        AddRaw(rows.Count(r => r.Status == CaseStatus.Failed), "failed");
        AddRaw(rows.Count(r => r.Status is CaseStatus.BeforeOnlyNotSelected or CaseStatus.BeforeOnlyMissing), "before only");
        AddRaw(rows.Count(r => r.Status is CaseStatus.AfterOnlyNotSelected or CaseStatus.AfterOnlyMissing), "after only");
        return string.Join(" · ", parts);

        void Add(int count, string noun)
        {
            if (count > 0)
            {
                parts.Add(Plural(count, noun));
            }
        }

        void AddRaw(int count, string label)
        {
            if (count > 0)
            {
                parts.Add($"{count} {label}");
            }
        }
    }
}
