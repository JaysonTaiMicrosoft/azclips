// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool;

/// <summary>
/// The current machine's identity. Read here rather than from BenchmarkDotNet, whose
/// <c>ProcessorName</c> can be <c>Unknown processor</c>.
/// </summary>
internal static class MachineInfo
{
    internal const string Unknown = "unknown";

    internal static EnvironmentInfo Current() =>
        new(Environment.MachineName, ProcessorName(), Environment.ProcessorCount, null, null, null);

    private static string ProcessorName()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                if (key?.GetValue("ProcessorNameString") is string name && !string.IsNullOrWhiteSpace(name))
                {
                    return name.Trim();
                }
            }
            else if (OperatingSystem.IsLinux() && File.Exists("/proc/cpuinfo"))
            {
                var line = File.ReadLines("/proc/cpuinfo").FirstOrDefault(l => l.StartsWith("model name", StringComparison.Ordinal));
                if (line?.Split(':', 2) is [_, var value] && !string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Fall through: an unreadable CPU model only weakens the machine-compatibility check.
        }

        return Unknown;
    }
}
