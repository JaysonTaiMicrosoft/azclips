// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool.Comparison;

/// <summary>Whether a run's selection would include a case, using the benchmark host's matching rules.</summary>
internal static class SelectionMatcher
{
    internal static bool Selects(Selection selection, CaseRecord record) =>
        Matches(selection.Platform, record.Platform)
        && Matches(selection.Extension, record.Extension)
        && (selection.Benchmark is null
            || string.Equals(selection.Benchmark, record.Method, StringComparison.OrdinalIgnoreCase)
            || string.Equals(selection.Benchmark, $"{record.Class}.{record.Method}", StringComparison.OrdinalIgnoreCase));

    private static bool Matches(string? filter, string value) =>
        filter is null || string.Equals(filter, value, StringComparison.OrdinalIgnoreCase);
}
