// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Text.Json;
using Benchmark.Selection;

namespace Benchmark.Tests;

public class CaseListTests
{
    private static IReadOnlyList<CaseListEntry> Build(BenchmarkSelection selection, MeasurementCounts? countsOverride) =>
        CaseList.Build(
            SelectionResolver.Resolve(selection, BenchmarkCatalog.CommandTypes()),
            t => BenchmarkConfigFactory.Create(t, Path.GetTempPath(), countsOverride, selection.ToFilter()));

    [Fact]
    public void Build_RecordsIdentityLabelsAndResolvedSettings()
    {
        var cases = Build(new BenchmarkSelection("CLI", "RESOURCES", "ListResourceGroups"), new MeasurementCounts(10, 10));

        var only = Assert.Single(cases);
        Assert.Equal("CLI/Resources/ResourceGroupBenchmarks.ListResourceGroups", only.Id);
        Assert.Equal(("CLI", "Resources", "ResourceGroupBenchmarks", "ListResourceGroups"),
            (only.Platform, only.Extension, only.Class, only.Method));
        Assert.Equal("CLI: List RG", only.DisplayName);
        Assert.Equal("Benchmark.CLI.ResourceGroupBenchmarks.ListResourceGroups", only.FullName);
        Assert.Empty(only.Parameters);
        Assert.Equal(new CaseListSettings(10, 10, 1, 1, "RemoveAll"), only.Settings);
    }

    [Fact]
    public void Build_WithoutOverride_RecordsTheClassCounts()
    {
        var cases = Build(new BenchmarkSelection("PS", "MANAGEDSERVICEIDENTITY", null), countsOverride: null);

        Assert.Contains(cases, c => c.Class == "FederatedIdentityCredentialBenchmarks" && c.Settings.WarmupCount == 1000);
        Assert.Contains(cases, c => c.Class == "UserAssignedIdentityBenchmarks" && c.Settings.WarmupCount == 5000);
        Assert.All(cases, c => Assert.Equal("PS", c.Platform));
    }

    [Fact]
    public void Write_ProducesSchemaVersionOneInCamelCase()
    {
        var path = Path.Combine(Path.GetTempPath(), $"cases-{Guid.NewGuid():N}.json");
        try
        {
            CaseList.Write(path, Build(new BenchmarkSelection("CLI", "RESOURCES", "GetResourceGroup"), new MeasurementCounts(10, 10)));

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            Assert.Equal(1, document.RootElement.GetProperty("schemaVersion").GetInt32());
            var entry = Assert.Single(document.RootElement.GetProperty("cases").EnumerateArray());
            Assert.Equal("GetResourceGroup", entry.GetProperty("method").GetString());
            Assert.Equal(10, entry.GetProperty("settings").GetProperty("warmupCount").GetInt32());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
