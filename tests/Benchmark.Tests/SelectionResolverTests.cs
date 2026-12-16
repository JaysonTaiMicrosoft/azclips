// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Benchmark.Selection;

namespace Benchmark.Tests;

public class SelectionResolverTests
{
    private static readonly Type[] s_catalog = BenchmarkCatalog.CommandTypes();

    [Fact]
    public void Resolve_NoFilters_SelectsEveryCommandClass()
    {
        Assert.Equal(s_catalog, SelectionResolver.Resolve(new BenchmarkSelection(null, null, null), s_catalog));
    }

    [Fact]
    public void Resolve_MethodName_SelectsThatBenchmarkOnBothProducts()
    {
        var types = SelectionResolver.Resolve(new BenchmarkSelection(null, null, "ListResourceGroups"), s_catalog);

        Assert.Equal([typeof(CLI.ResourceGroupBenchmarks), typeof(PS.ResourceGroupBenchmarks)], types);
    }

    [Fact]
    public void Resolve_ClassQualifiedName_IsCaseInsensitiveAndIntersectsTheProduct()
    {
        var types = SelectionResolver.Resolve(
            new BenchmarkSelection("CLI", "RESOURCES", "resourcegroupbenchmarks.listresourcegroups"), s_catalog);

        Assert.Equal([typeof(CLI.ResourceGroupBenchmarks)], types);
    }

    [Fact]
    public void Resolve_UnknownExtension_FailsAndListsTheValidExtensions()
    {
        var error = Assert.Throws<BenchmarkSelectionException>(
            () => SelectionResolver.Resolve(new BenchmarkSelection(null, "STORAGE", "ListResourceGroups"), s_catalog));

        Assert.Contains("Unknown extension 'STORAGE'", error.Message);
        Assert.Contains("Resources", error.Message);
    }

    [Fact]
    public void Resolve_BenchmarkOutsideTheExtension_FailsAndListsThatExtensionsBenchmarks()
    {
        var error = Assert.Throws<BenchmarkSelectionException>(
            () => SelectionResolver.Resolve(new BenchmarkSelection(null, "KEYVAULT", "ListResourceGroups"), s_catalog));

        Assert.Contains("No benchmark matches 'ListResourceGroups'", error.Message);
        Assert.Contains("KeyVaultBenchmarks.SetSecret", error.Message);
        Assert.DoesNotContain("ResourceGroupBenchmarks", error.Message);
    }

    [Fact]
    public void Resolve_UnknownBenchmark_Fails()
    {
        var error = Assert.Throws<BenchmarkSelectionException>(
            () => SelectionResolver.Resolve(new BenchmarkSelection("PS", null, "NoSuchBenchmark"), s_catalog));

        Assert.Contains("No benchmark matches 'NoSuchBenchmark'", error.Message);
    }

    [Fact]
    public void Resolve_UnknownProduct_Fails()
    {
        var error = Assert.Throws<BenchmarkSelectionException>(
            () => SelectionResolver.Resolve(new BenchmarkSelection("JAVA", null, null), s_catalog));

        Assert.Contains("Unknown product 'JAVA'", error.Message);
    }

    [Fact]
    public void ToFilter_WithoutBenchmark_IsNull()
    {
        Assert.Null(new BenchmarkSelection("CLI", null, null).ToFilter());
    }
}
