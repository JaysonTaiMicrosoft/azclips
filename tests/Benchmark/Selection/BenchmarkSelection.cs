// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using BenchmarkDotNet.Filters;

namespace Benchmark.Selection;

/// <summary>
/// The product, extension, and benchmark filters. Filters intersect; a <see langword="null"/> or
/// <c>ALL</c> product or extension, and a <see langword="null"/> benchmark, match everything.
/// </summary>
/// <param name="Benchmark">A method name (<c>ListResourceGroups</c>) or <c>Class.Method</c>, matched case-insensitively.</param>
internal sealed record BenchmarkSelection(string? Product, string? Extension, string? Benchmark)
{
    internal static bool IsAll(string? value) =>
        string.IsNullOrEmpty(value) || string.Equals(value, "ALL", StringComparison.OrdinalIgnoreCase);

    internal bool MatchesType(Type type) =>
        (IsAll(Product) || string.Equals(Product, BenchmarkCatalog.ProductOf(type), StringComparison.OrdinalIgnoreCase))
        && (IsAll(Extension) || string.Equals(Extension, BenchmarkCatalog.ExtensionOf(type), StringComparison.OrdinalIgnoreCase));

    internal bool MatchesMethod(Type type, string method) =>
        Benchmark is null
        || string.Equals(Benchmark, method, StringComparison.OrdinalIgnoreCase)
        || string.Equals(Benchmark, $"{type.Name}.{method}", StringComparison.OrdinalIgnoreCase);

    /// <summary>The BenchmarkDotNet filter for <see cref="Benchmark"/>, or <see langword="null"/> when it is unset.</summary>
    internal IFilter? ToFilter() =>
        Benchmark is null
            ? null
            : new SimpleFilter(bc => MatchesMethod(bc.Descriptor.Type, bc.Descriptor.WorkloadMethod.Name));
}
