// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Azclips.Perf.Tool.Model;

/// <summary>What tools/Perf/perf.ps1 knows about a run before normalization: <c>context.json</c>.</summary>
internal sealed record RunContext(
    string Name,
    DateTimeOffset CreatedAtUtc,
    SourceInfo Source,
    BuildInfo Build,
    Selection Selection,
    int HostExitCode);
