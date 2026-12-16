// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Globalization;
using System.Text;
using Azclips.Perf.Tool.Comparison;
using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool.Report;

/// <summary>
/// A self-contained HTML report: inline CSS, native &lt;details&gt;, no scripts or external assets.
/// Expands platform → extension → benchmark → diagnostics. There is deliberately no summed suite score.
/// </summary>
internal static class HtmlReportWriter
{
    internal const string Missing = "—";

    private const string Css = """
        body { font-family: Segoe UI, system-ui, sans-serif; margin: 2rem; color: #1f2328; }
        h2, h3 { display: inline; font-size: 1.1rem; }
        summary { cursor: pointer; margin: .5rem 0; }
        details.extension { margin-left: 1.5rem; }
        table { border-collapse: collapse; margin: .5rem 0 1rem; }
        th, td { border: 1px solid #d0d7de; padding: .25rem .5rem; text-align: left; vertical-align: top; }
        td.num { text-align: right; font-variant-numeric: tabular-nums; }
        .headline { font-size: 1.2rem; font-weight: 600; }
        .banner { padding: .5rem .75rem; border-radius: 6px; }
        .banner.incompatible { background: #ffebe9; }
        .banner.warning { background: #fff8c5; }
        tr.regression td:last-child { background: #ffebe9; font-weight: 600; }
        tr.improvement td:last-child { background: #dafbe1; font-weight: 600; }
        tr.failed td:last-child, tr.incompatible td:last-child { background: #fff8c5; }
        tr.unmatched td { color: #656d76; }
        tr.diagnostics > td { border-top: none; }
        """;

    internal static string Render(RunRecord before, RunRecord after, ComparisonResult result, string beforeHref, string afterHref)
    {
        var html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html>")
            .AppendLine("<html lang=\"en\"><head><meta charset=\"utf-8\">")
            .AppendLine($"<title>{E(before.Name)} vs {E(after.Name)}</title>")
            .AppendLine($"<style>{Css}</style></head><body>")
            .AppendLine($"<h1>{E(before.Name)} → {E(after.Name)}</h1>")
            .AppendLine($"<p class=\"headline\">{E(Headline(result))}</p>");

        foreach (var issue in result.RunIncompatibilities)
        {
            html.AppendLine($"<p class=\"banner incompatible\">Not comparable: {E(issue)}</p>");
        }
        foreach (var warning in result.Warnings)
        {
            html.AppendLine($"<p class=\"banner warning\">{E(warning)}</p>");
        }

        AppendRuns(html, before, after);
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

        return html.AppendLine("</body></html>").ToString();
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

    private static void AppendRuns(StringBuilder html, RunRecord before, RunRecord after)
    {
        html.AppendLine("<h2>Runs</h2><table><thead><tr><th></th><th>Before</th><th>After</th></tr></thead><tbody>");
        Row("Name", r => r.Name);
        Row("Commit", r => r.Source.Commit[..Math.Min(12, r.Source.Commit.Length)] + (r.Source.Dirty ? " + uncommitted changes" : ""));
        Row("Changed paths", r => r.Source.Dirty && r.Source.ChangedPaths.Count > 0 ? string.Join(", ", r.Source.ChangedPaths) : Missing);
        Row("Source", r => r.Source.RequestedRef is { } requested ? $"-Ref {requested}" : "working tree");
        Row("Selection", r => $"platform {r.Selection.Platform ?? "all"}, extension {r.Selection.Extension ?? "all"}, benchmark {r.Selection.Benchmark ?? "all"}");
        Row("Settings", r => r.Cases.Select(c => Describe(c.Settings)).Distinct(StringComparer.Ordinal).DefaultIfEmpty(Missing).Aggregate((x, y) => $"{x}; {y}"));
        Row("Machine", r => $"{r.Environment.MachineName} ({r.Environment.Processor}, {r.Environment.LogicalCores} logical cores)");
        Row("OS", r => r.Environment.Os ?? Missing);
        Row("Runtime", r => r.Environment.Runtime ?? Missing);
        Row("BenchmarkDotNet", r => r.Environment.BenchmarkDotNet ?? Missing);
        Row("Created (UTC)", r => r.CreatedAtUtc.UtcDateTime.ToString("u", CultureInfo.InvariantCulture));
        html.AppendLine("</tbody></table>");

        void Row(string label, Func<RunRecord, string> value) =>
            html.AppendLine($"<tr><th>{E(label)}</th><td>{E(value(before))}</td><td>{E(value(after))}</td></tr>");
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

        html.AppendLine("<table><thead><tr><th></th><th>Before</th><th>After</th></tr></thead><tbody>");
        Text("Outcome", c => c.Reason is null ? c.Outcome.ToString() : $"{c.Outcome} — {c.Reason}");
        Text("n", c => c.Statistics?.N.ToString(CultureInfo.InvariantCulture) ?? Missing);
        Text("Median", c => c.Statistics is { } s ? Format.Duration(s.Median) : Missing);
        Text("Min", c => c.Statistics is { } s ? Format.Duration(s.Min) : Missing);
        Text("Max", c => c.Statistics is { } s ? Format.Duration(s.Max) : Missing);
        Text("99.9% CI", c => c.Statistics is { Ci999Lower: { } low, Ci999Upper: { } high } ? $"{Format.Duration(low)} – {Format.Duration(high)}" : Missing);
        Text("Allocated per operation", c => Format.Bytes(c.Statistics?.AllocatedBytes));
        Text("Settings", c => Describe(c.Settings));
        html.AppendLine($"<tr><th>Evidence</th><td>{Links(row.Before, beforeHref)}</td><td>{Links(row.After, afterHref)}</td></tr>");
        html.AppendLine("</tbody></table></details></td></tr>");

        void Text(string label, Func<CaseRecord, string> value) =>
            html.AppendLine($"<tr><th>{E(label)}</th><td>{E(Side(row.Before, value))}</td><td>{E(Side(row.After, value))}</td></tr>");
    }

    private static string Links(CaseRecord? record, string href)
    {
        if (record is null)
        {
            return E("Not in this run");
        }

        var links = new[] { ("export", record.Export), ("log", record.Log) }
            .Where(link => link.Item2 is not null)
            .Select(link => $"<a href=\"{E(href + link.Item2)}\">{E(link.Item1)}</a>")
            .ToArray();
        return links.Length == 0 ? E(Missing) : string.Join(" · ", links);
    }

    private static string Side(CaseRecord? record, Func<CaseRecord, string> value) =>
        record is null ? "Not in this run" : value(record);

    private static string Stat(CaseRecord? record, Func<CaseStatistics, string> value) =>
        record?.Statistics is { } statistics ? value(statistics) : Missing;

    private static string Describe(CaseSettings s) =>
        $"{s.WarmupCount} warmup, {s.IterationCount} measured, {s.InvocationCount} invocation, unroll {s.UnrollFactor}, outliers {s.OutlierMode}";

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

    private static string Plural(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";

    /// <summary>Escapes the HTML-significant characters only; WebUtility.HtmlEncode would also turn ± and µ into entities.</summary>
    private static string E(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal)
        .Replace("'", "&#39;", StringComparison.Ordinal);
}
