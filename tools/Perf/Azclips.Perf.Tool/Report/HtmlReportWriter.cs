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
/// or external assets. Expands platform → extension → case → diagnostics, in the single-run report's
/// layout with before and after drawn as twin lanes. There is deliberately no summed suite score.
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
            html.AppendLine($"<details open><summary><h2>{E(platform.Key)}</h2></summary>");
            foreach (var extension in platform.GroupBy(r => r.Extension, StringComparer.OrdinalIgnoreCase))
            {
                html.AppendLine($"<details open class=\"extension\"><summary><h3>{E(extension.Key)}</h3></summary>");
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
        if (result.Rows.Any(r => r.Before?.Statistics is not null || r.After?.Statistics is not null))
        {
            html.AppendLine("<p class=\"key\"><i class=\"k-before\"></i>before (top lane) · after (bottom lane): " +
                "<i class=\"k-regression\"></i>regression <i class=\"k-improvement\"></i>improvement <i class=\"k-unchanged\"></i>unchanged · " +
                "<i class=\"k-whisker\"></i>min–max <i class=\"k-median\"></i>median · worst regression first · click a row for diagnostics</p>");
        }
    }

    /// <summary>
    /// One row per case: compared cases from the largest regression to the largest improvement, then
    /// the rest. Each row draws before and after as <see cref="RangeChart.Lanes"/> on a shared axis and
    /// expands to a before/after diagnostics table.
    /// </summary>
    private static void AppendCases(StringBuilder html, IReadOnlyList<ComparisonRow> rows, string beforeHref, string afterHref)
    {
        var ordered = rows
            .Where(r => r.Status == CaseStatus.Compared)
            .OrderByDescending(r => r.DeltaPercent)
            .ThenBy(r => r.Key, StringComparer.Ordinal)
            .Concat(rows.Where(r => r.Status != CaseStatus.Compared))
            .ToArray();
        var scale = RangeChart.Scale(rows.SelectMany(r => new[] { r.Before, r.After }));

        html.AppendLine("<div class=\"cases compare\"><div class=\"case-row case-head\"><span>Benchmark</span>" +
            (scale is null ? "<span></span>" : RangeChart.Axis(scale)) +
            "<span class=\"num\">Before</span><span class=\"num\">After</span><span class=\"num\">Δ</span><span></span></div>");
        foreach (var row in ordered)
        {
            // The chip names the status; the full label overlays only rows with nothing to draw.
            var label = row.Before?.Statistics is null && row.After?.Statistics is null ? StatusLabel(row.Status) : null;
            html.AppendLine(
                $"<details class=\"case {CssClass(row)}\"><summary class=\"case-row\">" +
                $"<span class=\"name\" title=\"{E(row.Key)}\">{E(ShortName(row.DisplayName, row.Platform))}</span>" +
                RangeChart.Lanes(row.Before, row.After, scale, VerdictColor(row.Verdict), label) +
                $"<span class=\"num\">{MeanSd(row.Before)}</span><span class=\"num\">{MeanSd(row.After)}</span>" +
                $"<span class=\"num\">{Chip(row)}</span><span class=\"chevron\">›</span></summary>");
            AppendDiagnostics(html, row, beforeHref, afterHref);
            html.AppendLine("</details>");
        }
        html.AppendLine("</div>");
    }

    private static void AppendDiagnostics(StringBuilder html, ComparisonRow row, string beforeHref, string afterHref)
    {
        html.AppendLine("<div class=\"compare-diagnostics\">");
        if (row is { DeltaNs: { } delta, DeltaPercent: { } percent, Verdict: { } verdict })
        {
            var threshold = CaseComparer.ThresholdPercent.ToString("0", CultureInfo.InvariantCulture);
            html.AppendLine($"<p>Δ {E(Format.SignedDuration(delta))} ({E(Format.Percent(percent))}) · <b>{verdict}</b> " +
                $"{(verdict == Verdict.Unchanged ? "within" : "beyond")} ±{threshold}%</p>");
        }
        else
        {
            html.AppendLine($"<p><b>{E(StatusLabel(row.Status))}</b></p>");
        }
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
        html.AppendLine("</tbody></table></div>");
    }

    /// <summary>Already-escaped HTML: mean with the standard deviation beneath, or <see cref="HtmlParts.Missing"/>.</summary>
    private static string MeanSd(CaseRecord? record) =>
        record?.Statistics is { } s
            ? $"{E(Format.Duration(s.Mean))}<span class=\"sd\">± {E(Format.Duration(s.StdDev))}</span>"
            : E(Missing);

    /// <summary>Already-escaped HTML: the Δ% coloured by verdict, or a short status for rows without a delta.</summary>
    private static string Chip(ComparisonRow row) =>
        row is { DeltaPercent: { } percent, DeltaNs: { } delta, Verdict: { } verdict }
            ? $"<span class=\"chip {verdict.ToString().ToLowerInvariant()}\" title=\"{E(Format.SignedDuration(delta))}\">{E(Format.Percent(percent))}</span>"
            : $"<span class=\"chip status\">{E(ShortStatus(row.Status))}</span>";

    private static string VerdictColor(Verdict? verdict) => verdict switch
    {
        Verdict.Regression => "#cf222e",
        Verdict.Improvement => "#1a7f37",
        _ => "#0969da",
    };

    private static string ShortStatus(CaseStatus status) => status switch
    {
        CaseStatus.BeforeOnlyNotSelected or CaseStatus.BeforeOnlyMissing => "Before only",
        CaseStatus.AfterOnlyNotSelected or CaseStatus.AfterOnlyMissing => "After only",
        _ => StatusLabel(status),
    };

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
}
