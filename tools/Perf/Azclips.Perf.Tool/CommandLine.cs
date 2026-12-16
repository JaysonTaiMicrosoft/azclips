// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Azclips.Perf.Tool;

/// <summary>Parses <c>--name value</c> pairs. Every listed option is required; anything else is rejected.</summary>
internal static class CommandLine
{
    internal static IReadOnlyDictionary<string, string> Parse(IReadOnlyList<string> args, params string[] options)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i += 2)
        {
            var name = args[i];
            if (!options.Contains(name, StringComparer.Ordinal))
            {
                throw new ArgumentException($"Unknown option '{name}'.");
            }
            if (i + 1 >= args.Count)
            {
                throw new ArgumentException($"Option '{name}' needs a value.");
            }
            values[name] = args[i + 1];
        }

        var missing = options.Where(o => !values.ContainsKey(o)).ToArray();
        if (missing.Length > 0)
        {
            throw new ArgumentException($"Missing option(s): {string.Join(", ", missing)}.");
        }

        return values;
    }
}
