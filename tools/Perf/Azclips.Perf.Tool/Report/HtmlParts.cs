// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Globalization;
using System.Text;
using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool.Report;

/// <summary>A table row: its label and how to render its value for one run or case.</summary>
internal sealed record Field<T>(string Label, Func<T, string> Value);

/// <summary>
/// Pieces shared by the comparison and single-run reports: styling, escaping, the page frame,
/// evidence links, and the row definitions of the run and diagnostics tables. Each report renders
/// the same rows with its own number of value columns.
/// </summary>
internal static class HtmlParts
{
    internal const string Missing = "—";
    internal const string NotInRun = "Not in this run";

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

    /// <summary>The rows of the run table, in display order.</summary>
    internal static readonly IReadOnlyList<Field<RunRecord>> RunFields =
    [
        new("Name", r => r.Name),
        new("Commit", r => r.Source.Commit[..Math.Min(12, r.Source.Commit.Length)] + (r.Source.Dirty ? " + uncommitted changes" : "")),
        new("Changed paths", r => r.Source.Dirty && r.Source.ChangedPaths.Count > 0 ? string.Join(", ", r.Source.ChangedPaths) : Missing),
        new("Source", r => r.Source.RequestedRef is { } requested ? $"-Ref {requested}" : "working tree"),
        new("Selection", r => $"platform {r.Selection.Platform ?? "all"}, extension {r.Selection.Extension ?? "all"}, benchmark {r.Selection.Benchmark ?? "all"}"),
        new("Settings", r => r.Cases.Select(c => DescribeSettings(c.Settings)).Distinct(StringComparer.Ordinal).DefaultIfEmpty(Missing).Aggregate((x, y) => $"{x}; {y}")),
        new("Machine", r => $"{r.Environment.MachineName} ({r.Environment.Processor}, {r.Environment.LogicalCores} logical cores)"),
        new("OS", r => r.Environment.Os ?? Missing),
        new("Runtime", r => r.Environment.Runtime ?? Missing),
        new("BenchmarkDotNet", r => r.Environment.BenchmarkDotNet ?? Missing),
        new("Host exit code", r => r.HostExitCode.ToString(CultureInfo.InvariantCulture)),
        new("Created (UTC)", r => r.CreatedAtUtc.UtcDateTime.ToString("u", CultureInfo.InvariantCulture)),
    ];

    /// <summary>The rows of a case's diagnostics table, in display order. The evidence row is separate.</summary>
    internal static readonly IReadOnlyList<Field<CaseRecord>> DiagnosticFields =
    [
        new("Outcome", c => c.Reason is null ? c.Outcome.ToString() : $"{c.Outcome} — {c.Reason}"),
        new("n", c => c.Statistics?.N.ToString(CultureInfo.InvariantCulture) ?? Missing),
        new("Median", c => c.Statistics is { } s ? Format.Duration(s.Median) : Missing),
        new("Min", c => c.Statistics is { } s ? Format.Duration(s.Min) : Missing),
        new("Max", c => c.Statistics is { } s ? Format.Duration(s.Max) : Missing),
        new("99.9% CI", c => c.Statistics is { Ci999Lower: { } low, Ci999Upper: { } high } ? $"{Format.Duration(low)} – {Format.Duration(high)}" : Missing),
        new("Allocated per operation", c => Format.Bytes(c.Statistics?.AllocatedBytes)),
        new("Settings", c => DescribeSettings(c.Settings)),
    ];

    /// <summary>Starts a page: doctype, head with the shared CSS, and the &lt;h1&gt;.</summary>
    internal static StringBuilder Begin(string title, string heading) =>
        new StringBuilder()
            .AppendLine("<!DOCTYPE html>")
            .AppendLine("<html lang=\"en\"><head><meta charset=\"utf-8\">")
            .AppendLine($"<title>{E(title)}</title>")
            .AppendLine($"<style>{Css}</style></head><body>")
            .AppendLine($"<h1>{E(heading)}</h1>");

    internal static string End(StringBuilder html) => html.AppendLine("</body></html>").ToString();

    /// <summary>Opens a label/value table: an empty corner cell, then one header per value column.</summary>
    internal static void AppendTableHead(StringBuilder html, IReadOnlyList<string> columns) =>
        html.AppendLine("<table><thead><tr><th></th>" + string.Concat(columns.Select(c => $"<th>{E(c)}</th>")) + "</tr></thead><tbody>");

    /// <summary>One row per field, one cell per column; a <see langword="null"/> column renders as <see cref="NotInRun"/>.</summary>
    internal static void AppendFieldRows<T>(StringBuilder html, IReadOnlyList<Field<T>> fields, IReadOnlyList<T?> columns)
        where T : class
    {
        foreach (var field in fields)
        {
            html.AppendLine($"<tr><th>{E(field.Label)}</th>" +
                string.Concat(columns.Select(c => $"<td>{E(c is null ? NotInRun : field.Value(c))}</td>")) + "</tr>");
        }
    }

    /// <summary>The evidence row: each column's export and log links, relative to that column's run directory.</summary>
    internal static void AppendEvidenceRow(StringBuilder html, IReadOnlyList<(CaseRecord? Record, string Href)> columns) =>
        html.AppendLine("<tr><th>Evidence</th>" + string.Concat(columns.Select(c => $"<td>{Links(c.Record, c.Href)}</td>")) + "</tr>");

    /// <summary>Already-escaped HTML: the case's export and log links, or a marker.</summary>
    internal static string Links(CaseRecord? record, string href)
    {
        if (record is null)
        {
            return E(NotInRun);
        }

        var links = new[] { ("export", record.Export), ("log", record.Log) }
            .Where(link => link.Item2 is not null)
            .Select(link => $"<a href=\"{E(href + link.Item2)}\">{E(link.Item1)}</a>")
            .ToArray();
        return links.Length == 0 ? E(Missing) : string.Join(" · ", links);
    }

    /// <summary>A formatted statistic, or <see cref="Missing"/> when the case has none. Never a zero.</summary>
    internal static string Stat(CaseRecord? record, Func<CaseStatistics, string> value) =>
        record?.Statistics is { } statistics ? value(statistics) : Missing;

    internal static string DescribeSettings(CaseSettings s) =>
        $"{s.WarmupCount} warmup, {s.IterationCount} measured, {s.InvocationCount} invocation, unroll {s.UnrollFactor}, outliers {s.OutlierMode}";

    internal static string Plural(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";

    /// <summary>The path from a report directory to a run directory, as a URL prefix ending in '/'.</summary>
    internal static string RelativeHref(string from, string to) =>
        Path.GetRelativePath(from, to).Replace('\\', '/').TrimEnd('/') + "/";

    /// <summary>Escapes the HTML-significant characters only; WebUtility.HtmlEncode would also turn ± and µ into entities.</summary>
    internal static string E(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal)
        .Replace("'", "&#39;", StringComparison.Ordinal);
}
