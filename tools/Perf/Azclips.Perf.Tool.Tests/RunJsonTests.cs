// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool.Tests;

public class RunJsonTests
{
    [Fact]
    public void WriteThenReadRun_RoundTripsInCamelCase()
    {
        var directory = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var run = TestRuns.Run("before", [TestRuns.Case("ListResourceGroups", 1e7), TestRuns.Case("GetResourceGroup", null, CaseOutcome.NotRun)]);
            RunJson.Write(Path.Combine(directory, "run.json"), run);

            var text = File.ReadAllText(Path.Combine(directory, "run.json"));
            Assert.Contains("\"schemaVersion\": 1", text);
            Assert.Contains("\"outcome\": \"notRun\"", text);
            Assert.DoesNotContain("\"key\"", text);

            var read = RunJson.ReadRun(directory);
            Assert.Equal(run.Name, read.Name);
            Assert.Equal(run.Cases[0].Statistics, read.Cases[0].Statistics);
            Assert.Equal(CaseOutcome.NotRun, read.Cases[1].Outcome);
            Assert.Equal(run.Cases[0].Key, read.Cases[0].Key);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ReadRun_RejectsAnotherSchemaVersion()
    {
        var directory = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(directory, "run.json"), """{ "schemaVersion": 2 }""");

            var error = Assert.Throws<InvalidDataException>(() => RunJson.ReadRun(directory));
            Assert.Contains("schema version 2", error.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Key_IncludesParametersInNameOrder()
    {
        var withParameters = TestRuns.Case("List", 1) with { Parameters = new Dictionary<string, string> { ["Size"] = "10", ["Mode"] = "fast" } };

        Assert.Equal("CLI/Resources/ResourceGroupBenchmarks.List(Mode=fast, Size=10)", withParameters.Key);
        Assert.Equal("CLI/Resources/ResourceGroupBenchmarks.List", TestRuns.Case("List", 1).Key);
    }
}
