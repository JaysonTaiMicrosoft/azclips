// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Bdn;
using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool;

/// <summary><c>normalize --context &lt;file&gt; --cases &lt;file&gt; --run &lt;dir&gt;</c>: writes <c>&lt;dir&gt;/run.json</c>.</summary>
internal static class NormalizeCommand
{
    internal static int Run(IReadOnlyList<string> args)
    {
        var options = CommandLine.Parse(args, "--context", "--cases", "--run");
        var runRoot = Path.GetFullPath(options["--run"]);
        var bdnRoot = Path.Combine(runRoot, "bdn");

        var context = RunJson.Read<RunContext>(options["--context"]);
        var cases = RunJson.ReadCaseList(options["--cases"]);
        var reports = BdnExportReader.ReadAll(bdnRoot, runRoot);
        var logs = Directory.Exists(bdnRoot)
            ? Directory.EnumerateFiles(bdnRoot, "*.log").Select(p => BdnExportReader.ToRelative(runRoot, p)).Order(StringComparer.Ordinal).ToArray()
            : [];

        var run = Normalizer.Normalize(context, cases, reports, logs, MachineInfo.Current());
        RunJson.Write(Path.Combine(runRoot, "run.json"), run);

        int Count(CaseOutcome outcome) => run.Cases.Count(c => c.Outcome == outcome);
        Console.WriteLine(
            $"[perf] {run.Cases.Count} expected: {Count(CaseOutcome.Succeeded)} succeeded, " +
            $"{Count(CaseOutcome.Failed)} failed, {Count(CaseOutcome.NotRun)} not run");
        return 0;
    }
}
