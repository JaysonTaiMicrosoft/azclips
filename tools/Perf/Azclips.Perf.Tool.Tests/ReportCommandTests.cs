// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using static Azclips.Perf.Tool.Tests.TestRuns;

namespace Azclips.Perf.Tool.Tests;

public class ReportCommandTests
{
    [Fact]
    public void Run_WritesTheReportWithLinksRelativeToIt()
    {
        var store = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var directory = Directory.CreateDirectory(Path.Combine(store, "runs", "after")).FullName;
            RunJson.Write(Path.Combine(directory, "run.json"), Run("after", [Case("List", 1e7)]));
            var output = Path.Combine(store, "reports", "after.html");

            var exitCode = ReportCommand.Run(["--run", directory, "--out", output]);

            Assert.Equal(0, exitCode);
            var html = File.ReadAllText(output);
            Assert.Contains("1 of 1 expected case succeeded.", html);
            Assert.Contains("href=\"../runs/after/bdn/", html);
        }
        finally
        {
            Directory.Delete(store, recursive: true);
        }
    }
}
