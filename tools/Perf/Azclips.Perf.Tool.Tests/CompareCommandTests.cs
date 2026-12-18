// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using static Azclips.Perf.Tool.Tests.TestRuns;

namespace Azclips.Perf.Tool.Tests;

public class CompareCommandTests
{
    [Fact]
    public void Run_WritesTheReportNextToTheRuns()
    {
        var store = Directory.CreateTempSubdirectory().FullName;
        try
        {
            foreach (var name in new[] { "before", "after" })
            {
                var directory = Directory.CreateDirectory(Path.Combine(store, "runs", name)).FullName;
                RunJson.Write(Path.Combine(directory, "run.json"), Run(name, [Case("List", 1e7)]));
            }
            var output = Path.Combine(store, "reports", "before-vs-after.html");

            var exitCode = CompareCommand.Run(["--before", Path.Combine(store, "runs", "before"), "--after", Path.Combine(store, "runs", "after"), "--out", output]);

            Assert.Equal(0, exitCode);
            Assert.Contains("href=\"../runs/before/", File.ReadAllText(output));
        }
        finally
        {
            Directory.Delete(store, recursive: true);
        }
    }
}
