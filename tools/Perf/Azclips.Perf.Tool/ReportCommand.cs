// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Report;

namespace Azclips.Perf.Tool;

/// <summary><c>report --run &lt;dir&gt; --out &lt;file&gt;</c>: writes the single-run HTML report.</summary>
internal static class ReportCommand
{
    internal static int Run(IReadOnlyList<string> args)
    {
        var options = CommandLine.Parse(args, "--run", "--out");
        var runDirectory = Path.GetFullPath(options["--run"]);
        var output = Path.GetFullPath(options["--out"]);
        var reportDirectory = Path.GetDirectoryName(output)!;

        var run = RunJson.ReadRun(runDirectory);

        Directory.CreateDirectory(reportDirectory);
        File.WriteAllText(output, RunReportWriter.Render(run, HtmlParts.RelativeHref(reportDirectory, runDirectory)));

        Console.WriteLine($"[perf] {RunReportWriter.Headline(run)}");
        return 0;
    }
}
