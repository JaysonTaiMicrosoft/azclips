// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Globalization;
using System.Text;
using Azclips.Perf.Tool.Model;
using static Azclips.Perf.Tool.Report.HtmlParts;

namespace Azclips.Perf.Tool.Report;

/// <summary>An axis from zero to the last tick, in nanoseconds.</summary>
internal sealed record RangeScale(IReadOnlyList<double> Ticks)
{
    internal double Max => Ticks[^1];

    /// <summary>The position of <paramref name="nanoseconds"/> as a percentage of the axis.</summary>
    internal double Percent(double nanoseconds) => nanoseconds / Max * 100;
}

/// <summary>
/// The pieces of a range column: a header axis and, per case, a glyph with a bar from zero to the
/// mean, a min–max whisker and a median tick. Cases share one scale so their glyphs compare
/// directly. The single-run report draws one glyph per row; the comparison report draws two lanes,
/// before above after. A case without statistics never draws a zero.
/// </summary>
internal static class RangeChart
{
    private const double SingleHeight = 22;
    private const double LanesHeight = 30;
    private const string Grid = "#eaeef2";

    private sealed record Palette(string Bar, double BarOpacity, string Ink, string Median);

    private static readonly Palette Single = new("#54aeff", .55, "#1f2328", "#0969da");
    private static readonly Palette Before = new("#8c959f", .45, "#57606a", "#57606a");

    /// <summary>The shared scale for <paramref name="cases"/>, or <see langword="null"/> when none has statistics.</summary>
    internal static RangeScale? Scale(IEnumerable<CaseRecord?> cases)
    {
        var maxima = cases.Select(c => c?.Statistics).OfType<CaseStatistics>().Select(s => s.Max).ToArray();
        return maxima.Length == 0 ? null : new RangeScale(Ticks(maxima.Max()));
    }

    /// <summary>Evenly spaced ticks from zero, about five of them, with a 1, 2, 2.5 or 5 step; the last covers <paramref name="max"/>.</summary>
    internal static double[] Ticks(double max)
    {
        var raw = max / 5;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var step = new[] { 1, 2, 2.5, 5, 10 }.Select(m => m * magnitude).First(s => s >= raw);
        var count = (int)Math.Ceiling(max / step - 1e-9);
        return Enumerable.Range(0, count + 1).Select(i => i * step).ToArray();
    }

    /// <summary>Already-escaped HTML: the tick labels, positioned to line up with the glyphs below.</summary>
    internal static string Axis(RangeScale scale) =>
        "<span class=\"axis\">" +
        string.Concat(scale.Ticks.Select(t => $"<span style=\"left:{P(scale.Percent(t))}%\">{E(Format.AxisDuration(t, scale.Max))}</span>")) +
        "</span>";

    /// <summary>Already-escaped HTML: the case's glyph, or its outcome when it has no statistics.</summary>
    internal static string Glyph(CaseRecord record, RangeScale? scale)
    {
        if (record.Statistics is not { } s || scale is null)
        {
            return $"<span class=\"plot\">{Svg(scale, "", SingleHeight)}<span class=\"outcome\">{E(RunReportWriter.OutcomeLabel(record.Outcome))}</span></span>";
        }

        return $"<span class=\"plot\" title=\"{E(Describe(s))}\">{Svg(scale, Marks(s, scale, SingleHeight / 2, 12, Single), SingleHeight)}</span>";
    }

    /// <summary>
    /// Already-escaped HTML: before's glyph in grey on the top lane and after's in <paramref name="afterColor"/>
    /// below. A side without statistics leaves its lane empty; <paramref name="label"/>, when given, overlays the row.
    /// </summary>
    internal static string Lanes(CaseRecord? before, CaseRecord? after, RangeScale? scale, string afterColor, string? label)
    {
        var marks = new StringBuilder();
        var tooltip = new List<string>();
        if (scale is not null && before?.Statistics is { } b)
        {
            marks.Append(Marks(b, scale, 8, 8, Before));
            tooltip.Add($"Before: {Describe(b)}");
        }
        if (scale is not null && after?.Statistics is { } a)
        {
            marks.Append(Marks(a, scale, LanesHeight - 8, 8, new Palette(afterColor, .6, Single.Ink, afterColor)));
            tooltip.Add($"After: {Describe(a)}");
        }

        var title = tooltip.Count == 0 ? "" : $" title=\"{E(string.Join("\n", tooltip))}\"";
        var overlay = label is null ? "" : $"<span class=\"outcome\">{E(label)}</span>";
        return $"<span class=\"plot lanes\"{title}>{Svg(scale, marks.ToString(), LanesHeight)}{overlay}</span>";
    }

    private static string Marks(CaseStatistics s, RangeScale scale, double y, double barHeight, Palette palette)
    {
        var cap = barHeight / 3;
        var tick = barHeight / 2 + 2;
        var marks = new StringBuilder()
            .Append($"<rect x=\"0\" y=\"{P(y - barHeight / 2)}\" width=\"{P(scale.Percent(s.Mean))}\" height=\"{P(barHeight)}\" fill=\"{palette.Bar}\" fill-opacity=\"{P(palette.BarOpacity)}\"/>")
            .Append(Line(scale.Percent(s.Min), y, scale.Percent(s.Max), y, palette.Ink, 1.3));
        foreach (var end in (double[])[s.Min, s.Max])
        {
            marks.Append(Line(scale.Percent(end), y - cap, scale.Percent(end), y + cap, palette.Ink, 1.3));
        }
        return marks.Append(Line(scale.Percent(s.Median), y - tick, scale.Percent(s.Median), y + tick, palette.Median, 2.5)).ToString();
    }

    private static string Describe(CaseStatistics s) =>
        $"mean {Format.Measurement(s)}, median {Format.Duration(s.Median)}, min {Format.Duration(s.Min)}, max {Format.Duration(s.Max)}";

    // The viewBox is 100 wide so x is a percentage; non-scaling strokes keep lines crisp as it stretches.
    private static string Svg(RangeScale? scale, string marks, double height)
    {
        var grid = scale is null
            ? ""
            : string.Concat(scale.Ticks.Select(t => Line(scale.Percent(t), 0, scale.Percent(t), height, Grid, 1)));
        return $"<svg viewBox=\"0 0 100 {P(height)}\" preserveAspectRatio=\"none\" aria-hidden=\"true\">{grid}{marks}</svg>";
    }

    private static string Line(double x1, double y1, double x2, double y2, string stroke, double width) =>
        $"<line x1=\"{P(x1)}\" y1=\"{P(y1)}\" x2=\"{P(x2)}\" y2=\"{P(y2)}\" stroke=\"{stroke}\" stroke-width=\"{P(width)}\" vector-effect=\"non-scaling-stroke\"/>";

    private static string P(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
