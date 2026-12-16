// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Azclips.Perf.Tool;

/// <summary>Internal helper for tools/Perf/perf.ps1. Not a user-facing command line.</summary>
internal static class Program
{
    internal static int Main(string[] args)
    {
        Console.Error.WriteLine("usage: Azclips.Perf.Tool normalize|compare [options] (invoked by tools/Perf/perf.ps1)");
        return 2;
    }
}
