// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Comparison;
using Azclips.Perf.Tool.Model;
using static Azclips.Perf.Tool.Tests.TestRuns;

namespace Azclips.Perf.Tool.Tests;

public class CaseComparerTests
{
    private static ComparisonRow Single(RunRecord before, RunRecord after) =>
        Assert.Single(CaseComparer.Compare(before, after).Rows);

    [Theory]
    [InlineData(12_000_000, nameof(Verdict.Regression), 20.0)]
    [InlineData(8_000_000, nameof(Verdict.Improvement), -20.0)]
    [InlineData(11_500_000, nameof(Verdict.Unchanged), 15.0)]
    [InlineData(8_500_000, nameof(Verdict.Unchanged), -15.0)]
    public void Compare_BothSucceeded_ClassifiesByThreshold(double afterMean, string verdict, double percent)
    {
        var row = Single(Run("before", [Case("List", 10_000_000)]), Run("after", [Case("List", afterMean)]));

        Assert.Equal(CaseStatus.Compared, row.Status);
        Assert.Equal(Enum.Parse<Verdict>(verdict), row.Verdict);
        Assert.Equal(percent, row.DeltaPercent!.Value, precision: 6);
        Assert.Equal(afterMean - 10_000_000, row.DeltaNs);
    }

    [Fact]
    public void Compare_FullBeforeFocusedAfter_MarksOtherCasesBeforeOnlyNotSelected()
    {
        var before = Run("before", [Case("List", 1e7), Case("Get", 1e7)]);
        var after = Run("after", [Case("List", 1e7)], selection: new Selection("CLI", "Resources", "List"));

        var rows = CaseComparer.Compare(before, after).Rows;

        var get = rows.Single(r => r.Method == "Get");
        Assert.Equal(CaseStatus.BeforeOnlyNotSelected, get.Status);
        Assert.Null(get.DeltaNs);
        Assert.Null(get.Verdict);
        Assert.Equal(CaseStatus.Compared, rows.Single(r => r.Method == "List").Status);
    }

    [Fact]
    public void Compare_FocusedBeforeFullAfter_MarksOtherCasesAfterOnlyNotSelected()
    {
        var before = Run("before", [Case("List", 1e7)], selection: new Selection(null, null, "resourcegroupbenchmarks.list"));
        var after = Run("after", [Case("List", 1e7), Case("Get", 1e7)]);

        Assert.Equal(CaseStatus.AfterOnlyNotSelected, CaseComparer.Compare(before, after).Rows.Single(r => r.Method == "Get").Status);
    }

    [Fact]
    public void Compare_CaseSelectedButAbsentFromTheOtherRevision_IsMissing()
    {
        var removed = CaseComparer.Compare(Run("before", [Case("Old", 1e7)]), Run("after", []));
        var added = CaseComparer.Compare(Run("before", []), Run("after", [Case("New", 1e7)]));

        Assert.Equal(CaseStatus.BeforeOnlyMissing, Assert.Single(removed.Rows).Status);
        Assert.Equal(CaseStatus.AfterOnlyMissing, Assert.Single(added.Rows).Status);
    }

    [Theory]
    [InlineData(nameof(CaseOutcome.NotRun))]
    [InlineData(nameof(CaseOutcome.Failed))]
    public void Compare_FailureOnEitherSide_IsFailedWithoutADelta(string outcome)
    {
        var row = Single(Run("before", [Case("List", 1e7)]), Run("after", [Case("List", null, Enum.Parse<CaseOutcome>(outcome))]));

        Assert.Equal(CaseStatus.Failed, row.Status);
        Assert.Null(row.DeltaNs);
        Assert.Null(row.DeltaPercent);
        Assert.Contains(row.Notes, n => n.Contains("setup failed", StringComparison.Ordinal) && n.StartsWith("After:", StringComparison.Ordinal));
    }

    [Fact]
    public void Compare_DifferentSettings_IsIncompatible()
    {
        var row = Single(
            Run("before", [Case("List", 1e7, settings: LocalSettings with { WarmupCount = 5000 })]),
            Run("after", [Case("List", 1e7)]));

        Assert.Equal(CaseStatus.Incompatible, row.Status);
        Assert.Null(row.DeltaNs);
        Assert.Contains("warmupCount 5000 vs 10", row.Notes);
    }

    [Fact]
    public void Compare_DifferentMachines_MakesEveryCaseIncompatible()
    {
        var result = CaseComparer.Compare(
            Run("before", [Case("List", 1e7), Case("Get", 1e7)], machine: "machine-1"),
            Run("after", [Case("List", 1e7), Case("Get", 1e7)], machine: "machine-2"));

        Assert.Equal(["Machine differs: machine-1 vs machine-2"], result.RunIncompatibilities);
        Assert.All(result.Rows, r => Assert.Equal(CaseStatus.Incompatible, r.Status));
        Assert.Equal(0, result.ComparedCount);
    }

    [Fact]
    public void Compare_DifferentRuntime_WarnsButStillCompares()
    {
        var result = CaseComparer.Compare(
            Run("before", [Case("List", 1e7)], runtime: ".NET 10.0.1"),
            Run("after", [Case("List", 1e7)], runtime: ".NET 10.0.2"));

        Assert.Equal(["Runtime differs: .NET 10.0.1 vs .NET 10.0.2"], result.Warnings);
        Assert.Equal(1, result.ComparedCount);
    }

    [Fact]
    public void Compare_OrdersRowsByPlatformExtensionClassAndMethod()
    {
        var cases = new[] { Case("B", 1, platform: "PS"), Case("B", 1), Case("A", 1), Case("A", 1, extension: "Compute", @class: "VirtualMachineBenchmarks") };

        var rows = CaseComparer.Compare(Run("before", cases), Run("after", cases)).Rows;

        Assert.Equal(["CLI/Compute/VirtualMachineBenchmarks.A", "CLI/Resources/ResourceGroupBenchmarks.A", "CLI/Resources/ResourceGroupBenchmarks.B", "PS/Resources/ResourceGroupBenchmarks.B"],
            rows.Select(r => r.Key));
    }
}
