// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Comparison;
using Azclips.Perf.Tool.Report;

namespace Azclips.Perf.Tool;

/// <summary><c>compare --before &lt;dir&gt; --after &lt;dir&gt; --out &lt;file&gt;</c>: writes the HTML report.</summary>
internal static class CompareCommand
{
    internal static int Run(IReadOnlyList<string> args)
    {
        var options = CommandLine.Parse(args, "--before", "--after", "--out");
        var beforeDirectory = Path.GetFullPath(options["--before"]);
        var afterDirectory = Path.GetFullPath(options["--after"]);
        var output = Path.GetFullPath(options["--out"]);
        var reportDirectory = Path.GetDirectoryName(output)!;

        var before = RunJson.ReadRun(beforeDirectory);
        var after = RunJson.ReadRun(afterDirectory);
        var result = CaseComparer.Compare(before, after);

        Directory.CreateDirectory(reportDirectory);
        File.WriteAllText(output, HtmlReportWriter.Render(
            before, after, result, Href(reportDirectory, beforeDirectory), Href(reportDirectory, afterDirectory)));

        Console.WriteLine($"[perf] {HtmlReportWriter.Headline(result)}");
        return 0;
    }

    private static string Href(string from, string to) =>
        Path.GetRelativePath(from, to).Replace('\\', '/').TrimEnd('/') + "/";
}
