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
        .key { color: #656d76; font-size: .8rem; }
        .key i { display: inline-block; vertical-align: middle; margin: 0 .3rem 0 .6rem; }
        .key i.k-bar { width: 16px; height: 8px; background: rgba(84, 174, 255, .55); }
        .key i.k-whisker { width: 16px; height: 1.5px; background: #1f2328; }
        .key i.k-median { width: 2.5px; height: 12px; background: #0969da; }
        .key i.k-before { width: 16px; height: 8px; background: rgba(140, 149, 159, .45); }
        .key i.k-regression { width: 16px; height: 8px; background: rgba(207, 34, 46, .6); }
        .key i.k-improvement { width: 16px; height: 8px; background: rgba(26, 127, 55, .6); }
        .key i.k-unchanged { width: 16px; height: 8px; background: rgba(9, 105, 218, .6); }
        .cases { border: 1px solid #d0d7de; border-radius: 8px; overflow: hidden; margin: .5rem 0 1rem; max-width: 1100px; font-size: .9rem; }
        .case-row { display: grid; grid-template-columns: minmax(7rem, 14rem) minmax(12rem, 1fr) 7rem 5rem 3.5rem 1rem; gap: .75rem; align-items: center; padding: .4rem .75rem; }
        .cases.compare .case-row { grid-template-columns: minmax(6rem, 11rem) minmax(10rem, 1fr) 6rem 6rem 5.5rem 1rem; }
        .case-row .num { text-align: right; font-variant-numeric: tabular-nums; }
        .case-head { background: #f6f8fa; font-size: .75rem; font-weight: 600; color: #656d76; border-bottom: 1px solid #d0d7de; }
        details.case { border-bottom: 1px solid #eaeef2; }
        details.case:last-child { border-bottom: none; }
        details.case > summary { list-style: none; margin: 0; }
        details.case > summary::-webkit-details-marker { display: none; }
        details.case > summary:hover { background: #f6f8fa; }
        details.case.failed .name, details.case.incompatible .name, details.case.unmatched .name { color: #9a6700; }
        .sd { display: block; color: #656d76; font-size: .75rem; line-height: 1.1; }
        .plot { position: relative; }
        .plot svg { display: block; width: 100%; height: 22px; }
        .plot.lanes svg { height: 30px; }
        .plot .outcome { position: absolute; left: 6px; top: 1px; color: #9a6700; font-style: italic; white-space: nowrap; }
        .plot.lanes .outcome { left: auto; right: 4px; top: 6px; background: rgba(255, 255, 255, .85); padding: 0 4px; }
        .chip { display: inline-block; font-size: .8rem; font-weight: 600; padding: 1px 7px; border-radius: 999px; white-space: nowrap; }
        .chip.regression { background: #ffebe9; color: #cf222e; }
        .chip.improvement { background: #dafbe1; color: #1a7f37; }
        .chip.unchanged { background: #eaeef2; color: #57606a; }
        .chip.status { background: #fff8c5; color: #9a6700; font-weight: 500; }
        .compare-diagnostics { background: #f6f8fa; padding: .6rem .75rem .8rem 1.5rem; font-size: .8rem; }
        .compare-diagnostics p, .compare-diagnostics ul { margin: 0 0 .4rem; }
        .compare-diagnostics table { margin: 0; background: white; }
        .axis { position: relative; height: 1rem; font-weight: 400; container-type: inline-size; }
        .axis span { position: absolute; transform: translateX(-50%); white-space: nowrap; }
        .axis span:first-child { transform: none; }
        @container (max-width: 260px) { .axis span:nth-child(even) { visibility: hidden; } }
        .chevron { color: #8c959f; transition: transform .15s; }
        details.case[open] .chevron { transform: rotate(90deg); }
        dl.diagnostics { display: grid; grid-template-columns: repeat(auto-fill, minmax(11rem, 1fr)); gap: .5rem 1rem; margin: 0; padding: .6rem .75rem .8rem 1.5rem; background: #f6f8fa; font-size: .8rem; }
        dl.diagnostics dt { color: #656d76; }
        dl.diagnostics dd { margin: 0; font-variant-numeric: tabular-nums; }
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

    /// <summary>The display name without its platform prefix (<c>CLI: </c>), which the section heading already shows.</summary>
    internal static string ShortName(string displayName, string platform)
    {
        var prefix = platform + ": ";
        return displayName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && displayName.Length > prefix.Length
            ? displayName[prefix.Length..]
            : displayName;
    }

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
