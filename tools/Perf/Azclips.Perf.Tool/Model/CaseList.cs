// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Azclips.Perf.Tool.Model;

/// <summary>The expected cases written by the benchmark host's <c>--list-cases</c>.</summary>
internal sealed record CaseListDocument(int SchemaVersion, IReadOnlyList<CaseListEntry> Cases);

internal sealed record CaseListEntry(
    string Id,
    string Platform,
    string Extension,
    string Class,
    string Method,
    IReadOnlyDictionary<string, string> Parameters,
    string DisplayName,
    string FullName,
    CaseSettings Settings);
