// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Reflection;
using BenchmarkDotNet.Attributes;

namespace Benchmark.Selection;

/// <summary>The CLI and PowerShell command benchmark classes and their identity.</summary>
/// <remarks>Startup classes are a separate family and are never part of this catalog.</remarks>
internal static class BenchmarkCatalog
{
    /// <summary>
    /// Every concrete command class, ordered by extension, product, and name. A class missing
    /// <see cref="BenchmarkExtensionAttribute"/> is a hard error, which keeps the taxonomy honest.
    /// </summary>
    internal static Type[] CommandTypes()
    {
        var all = typeof(Program).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract)
            .Where(t => typeof(CLI.CLIBenchmarkBase).IsAssignableFrom(t)
                     || typeof(PS.PSBenchmarkBase).IsAssignableFrom(t))
            .ToArray();

        var untagged = all
            .Where(t => t.GetCustomAttribute<BenchmarkExtensionAttribute>() is null)
            .Select(t => t.Name)
            .ToArray();
        if (untagged.Length > 0)
        {
            throw new InvalidOperationException(
                $"Benchmark classes missing [BenchmarkExtension]: {string.Join(", ", untagged)}");
        }

        return all
            .OrderBy(ExtensionOf, StringComparer.OrdinalIgnoreCase)
            .ThenBy(ProductOf, StringComparer.Ordinal)
            .ThenBy(t => t.Name, StringComparer.Ordinal)
            .ToArray();
    }

    internal static string ProductOf(Type type) =>
        typeof(CLI.CLIBenchmarkBase).IsAssignableFrom(type) ? "CLI" : "PS";

    internal static string ExtensionOf(Type type) =>
        type.GetCustomAttribute<BenchmarkExtensionAttribute>()!.Name;

    internal static IEnumerable<string> MethodsOf(Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.GetCustomAttribute<BenchmarkAttribute>() is not null)
            .Select(m => m.Name);
}
