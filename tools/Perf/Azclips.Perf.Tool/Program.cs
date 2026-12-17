// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Text.Json;

namespace Azclips.Perf.Tool;

/// <summary>Internal helper for tools/Perf/perf.ps1. Not a user-facing command line.</summary>
internal static class Program
{
    internal static int Main(string[] args)
    {
        try
        {
            return args switch
            {
                ["normalize", .. var rest] => NormalizeCommand.Run(rest),
                ["compare", .. var rest] => CompareCommand.Run(rest),
                ["report", .. var rest] => ReportCommand.Run(rest),
                _ => Usage(),
            };
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException
                                       or JsonException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[perf] {ex.Message}");
            return 2;
        }
    }

    private static int Usage()
    {
        Console.Error.WriteLine("usage: Azclips.Perf.Tool normalize|compare|report [options] (invoked by tools/Perf/perf.ps1)");
        return 2;
    }
}
