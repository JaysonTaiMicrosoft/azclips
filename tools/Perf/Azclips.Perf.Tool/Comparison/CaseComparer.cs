// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool.Comparison;

/// <summary>Matches two runs case by case. Missing measurements never become zero deltas.</summary>
internal static class CaseComparer
{
    /// <summary>A change beyond this percentage is a regression or improvement. Edit by hand.</summary>
    internal const double ThresholdPercent = 15.0;

    internal static ComparisonResult Compare(RunRecord before, RunRecord after)
    {
        var runIssues = RunIncompatibilities(before, after);
        var beforeCases = before.Cases.ToDictionary(c => c.Key, StringComparer.Ordinal);
        var afterCases = after.Cases.ToDictionary(c => c.Key, StringComparer.Ordinal);

        var rows = beforeCases.Keys
            .Union(afterCases.Keys, StringComparer.Ordinal)
            .Select(key => Row(key, beforeCases.GetValueOrDefault(key), afterCases.GetValueOrDefault(key), before, after, runIssues))
            .OrderBy(r => r.Platform, StringComparer.Ordinal)
            .ThenBy(r => r.Extension, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Class, StringComparer.Ordinal)
            .ThenBy(r => r.Method, StringComparer.Ordinal)
            .ThenBy(r => r.Key, StringComparer.Ordinal)
            .ToArray();

        return new ComparisonResult(rows, runIssues, Warnings(before, after));
    }

    private static ComparisonRow Row(
        string key,
        CaseRecord? before,
        CaseRecord? after,
        RunRecord beforeRun,
        RunRecord afterRun,
        IReadOnlyList<string> runIssues)
    {
        if (before is null)
        {
            var status = SelectionMatcher.Selects(beforeRun.Selection, after!) ? CaseStatus.AfterOnlyMissing : CaseStatus.AfterOnlyNotSelected;
            return Unmeasured(key, status, null, after, OutcomeNotes(null, after));
        }

        if (after is null)
        {
            var status = SelectionMatcher.Selects(afterRun.Selection, before) ? CaseStatus.BeforeOnlyMissing : CaseStatus.BeforeOnlyNotSelected;
            return Unmeasured(key, status, before, null, OutcomeNotes(before, null));
        }

        if (before.Statistics is not { } b || after.Statistics is not { } a)
        {
            return Unmeasured(key, CaseStatus.Failed, before, after, OutcomeNotes(before, after));
        }

        var issues = runIssues.Concat(SettingsDifferences(before.Settings, after.Settings)).ToArray();
        if (issues.Length > 0)
        {
            return Unmeasured(key, CaseStatus.Incompatible, before, after, issues);
        }

        var delta = a.Mean - b.Mean;
        // Multiply first: delta / mean * 100 can land just above the threshold for an exact 15% change.
        var percent = delta * 100 / b.Mean;
        var verdict = percent > ThresholdPercent ? Verdict.Regression
            : percent < -ThresholdPercent ? Verdict.Improvement
            : Verdict.Unchanged;

        return new ComparisonRow(key, after.Platform, after.Extension, after.Class, after.Method, after.DisplayName,
            CaseStatus.Compared, before, after, delta, percent, verdict, []);
    }

    private static ComparisonRow Unmeasured(string key, CaseStatus status, CaseRecord? before, CaseRecord? after, IReadOnlyList<string> notes)
    {
        var any = (after ?? before)!;
        return new ComparisonRow(key, any.Platform, any.Extension, any.Class, any.Method, any.DisplayName,
            status, before, after, null, null, null, notes);
    }

    private static string[] OutcomeNotes(CaseRecord? before, CaseRecord? after) =>
        new[] { ("Before", before), ("After", after) }
            .Where(side => side.Item2 is { Outcome: not CaseOutcome.Succeeded })
            .Select(side => $"{side.Item1}: {Label(side.Item2!.Outcome)} — {side.Item2.Reason}")
            .ToArray();

    private static string Label(CaseOutcome outcome) => outcome switch
    {
        CaseOutcome.Failed => "failed",
        CaseOutcome.NotRun => "not run",
        _ => "succeeded",
    };

    private static IEnumerable<string> SettingsDifferences(CaseSettings before, CaseSettings after)
    {
        if (before.WarmupCount != after.WarmupCount)
        {
            yield return $"warmupCount {before.WarmupCount} vs {after.WarmupCount}";
        }
        if (before.IterationCount != after.IterationCount)
        {
            yield return $"iterationCount {before.IterationCount} vs {after.IterationCount}";
        }
        if (before.InvocationCount != after.InvocationCount)
        {
            yield return $"invocationCount {before.InvocationCount} vs {after.InvocationCount}";
        }
        if (before.UnrollFactor != after.UnrollFactor)
        {
            yield return $"unrollFactor {before.UnrollFactor} vs {after.UnrollFactor}";
        }
        if (!string.Equals(before.OutlierMode, after.OutlierMode, StringComparison.Ordinal))
        {
            yield return $"outlierMode {before.OutlierMode} vs {after.OutlierMode}";
        }
    }

    private static string[] RunIncompatibilities(RunRecord before, RunRecord after)
    {
        var issues = new List<string>();
        if (!string.Equals(before.Environment.MachineName, after.Environment.MachineName, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add($"Machine differs: {before.Environment.MachineName} vs {after.Environment.MachineName}");
        }
        if (before.Environment.Processor != MachineInfo.Unknown && after.Environment.Processor != MachineInfo.Unknown
            && !string.Equals(before.Environment.Processor, after.Environment.Processor, StringComparison.Ordinal))
        {
            issues.Add($"Processor differs: {before.Environment.Processor} vs {after.Environment.Processor}");
        }
        if (!string.Equals(before.Build.Configuration, after.Build.Configuration, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add($"Build configuration differs: {before.Build.Configuration} vs {after.Build.Configuration}");
        }
        return issues.ToArray();
    }

    private static string[] Warnings(RunRecord before, RunRecord after)
    {
        var warnings = new List<string>();
        Warn("Runtime", before.Environment.Runtime, after.Environment.Runtime);
        Warn("OS", before.Environment.Os, after.Environment.Os);
        Warn("BenchmarkDotNet", before.Environment.BenchmarkDotNet, after.Environment.BenchmarkDotNet);
        return warnings.ToArray();

        void Warn(string label, string? b, string? a)
        {
            if (b is not null && a is not null && !string.Equals(b, a, StringComparison.Ordinal))
            {
                warnings.Add($"{label} differs: {b} vs {a}");
            }
        }
    }
}
