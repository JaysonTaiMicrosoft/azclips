// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Globalization;
using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool.Report;

/// <summary>Formats nanosecond timings and percentages for the report.</summary>
internal static class Format
{
    private static readonly (double Scale, string Unit, int Digits)[] s_units =
        [(1e9, "s", 2), (1e6, "ms", 2), (1e3, "µs", 1), (1, "ns", 0)];

    internal static string Duration(double nanoseconds)
    {
        var (scale, unit, digits) = s_units.FirstOrDefault(u => Math.Abs(nanoseconds) >= u.Scale, s_units[^1]);
        return (nanoseconds / scale).ToString("N" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) + " " + unit;
    }

    /// <summary>An axis tick: one unit for the whole axis, chosen by its largest tick, without trailing zeros.</summary>
    internal static string AxisDuration(double nanoseconds, double axisMax)
    {
        if (nanoseconds == 0)
        {
            return "0";
        }

        var (scale, unit, _) = s_units.FirstOrDefault(u => axisMax >= u.Scale, s_units[^1]);
        return (nanoseconds / scale).ToString("0.##", CultureInfo.InvariantCulture) + " " + unit;
    }

    internal static string SignedDuration(double nanoseconds) =>
        (nanoseconds < 0 ? "−" : "+") + Duration(Math.Abs(nanoseconds));

    internal static string Percent(double percent) =>
        percent.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "%";

    internal static string Measurement(CaseStatistics statistics) =>
        $"{Duration(statistics.Mean)} ± {Duration(statistics.StdDev)}";

    /// <summary>Coefficient of variation: standard deviation as a percentage of the mean.</summary>
    internal static string Cv(CaseStatistics statistics) =>
        (statistics.StdDev / statistics.Mean * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";

    internal static string Bytes(double? bytes) =>
        bytes is { } value ? value.ToString("N0", CultureInfo.InvariantCulture) + " B" : HtmlParts.Missing;
}
