// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Benchmark.Selection;

/// <summary>Validates a <see cref="BenchmarkSelection"/> against the catalog before anything runs.</summary>
internal static class SelectionResolver
{
    /// <summary>The catalog classes with at least one benchmark the selection matches, in catalog order.</summary>
    /// <exception cref="BenchmarkSelectionException">
    /// The product or extension is unknown, or no benchmark matches every filter. The message lists the valid values.
    /// </exception>
    internal static Type[] Resolve(BenchmarkSelection selection, IReadOnlyList<Type> catalog)
    {
        if (!BenchmarkSelection.IsAll(selection.Product)
            && !string.Equals(selection.Product, "CLI", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(selection.Product, "PS", StringComparison.OrdinalIgnoreCase))
        {
            throw new BenchmarkSelectionException(
                $"Unknown product '{selection.Product}'. Use CLI, PS, STARTUP, or ALL.");
        }

        var extensions = catalog
            .Select(BenchmarkCatalog.ExtensionOf)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (!BenchmarkSelection.IsAll(selection.Extension)
            && !extensions.Contains(selection.Extension, StringComparer.OrdinalIgnoreCase))
        {
            throw new BenchmarkSelectionException(
                $"Unknown extension '{selection.Extension}'. Valid extensions: {string.Join(", ", extensions)}.");
        }

        var inScope = catalog.Where(selection.MatchesType).ToArray();
        var selected = inScope
            .Where(t => BenchmarkCatalog.MethodsOf(t).Any(m => selection.MatchesMethod(t, m)))
            .ToArray();
        if (selected.Length == 0)
        {
            var available = inScope
                .SelectMany(t => BenchmarkCatalog.MethodsOf(t).Select(m => $"{t.Name}.{m}"))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal);
            throw new BenchmarkSelectionException(
                $"No benchmark matches '{selection.Benchmark ?? "ALL"}' for product '{Describe(selection.Product)}' " +
                $"and extension '{Describe(selection.Extension)}'. Benchmarks in that scope: {string.Join(", ", available)}.");
        }

        return selected;
    }

    private static string Describe(string? filter) => BenchmarkSelection.IsAll(filter) ? "ALL" : filter!;
}
