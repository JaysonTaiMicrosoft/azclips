// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool.Comparison;

internal enum CaseStatus
{
    /// <summary>Both succeeded and are compatible; only these rows have a delta and verdict.</summary>
    Compared,

    /// <summary>Both succeeded, but settings, machine, or build configuration differ.</summary>
    Incompatible,

    /// <summary>In both runs, but failed or did not run on at least one side.</summary>
    Failed,

    /// <summary>Only in before, and after's selection excludes it.</summary>
    BeforeOnlyNotSelected,

    /// <summary>Only in before, although after's selection includes it: after's revision has no such case.</summary>
    BeforeOnlyMissing,

    /// <summary>Only in after, and before's selection excludes it.</summary>
    AfterOnlyNotSelected,

    /// <summary>Only in after, although before's selection includes it: before's revision has no such case.</summary>
    AfterOnlyMissing,
}

internal enum Verdict
{
    Regression,
    Improvement,
    Unchanged,
}

/// <param name="Notes">Why the row has no delta: outcomes, reasons, and incompatibilities.</param>
internal sealed record ComparisonRow(
    string Key,
    string Platform,
    string Extension,
    string Class,
    string Method,
    string DisplayName,
    CaseStatus Status,
    CaseRecord? Before,
    CaseRecord? After,
    double? DeltaNs,
    double? DeltaPercent,
    Verdict? Verdict,
    IReadOnlyList<string> Notes);

internal sealed record ComparisonResult(
    IReadOnlyList<ComparisonRow> Rows,
    IReadOnlyList<string> RunIncompatibilities,
    IReadOnlyList<string> Warnings)
{
    internal int ComparedCount => Rows.Count(r => r.Status == CaseStatus.Compared);
}
