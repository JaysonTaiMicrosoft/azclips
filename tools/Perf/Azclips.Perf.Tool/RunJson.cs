// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Text.Json;
using System.Text.Json.Serialization;
using Azclips.Perf.Tool.Model;

namespace Azclips.Perf.Tool;

/// <summary>Reads and writes the tool's JSON files.</summary>
internal static class RunJson
{
    internal const int SchemaVersion = 1;

    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    internal static T Read<T>(string path) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options)
        ?? throw new InvalidDataException($"{path} is empty.");

    /// <summary>Reads <c>run.json</c> from <paramref name="runDirectory"/>, rejecting other schema versions.</summary>
    internal static RunRecord ReadRun(string runDirectory) =>
        ReadVersioned<RunRecord>(Path.Combine(runDirectory, "run.json"));

    internal static CaseListDocument ReadCaseList(string path) => ReadVersioned<CaseListDocument>(path);

    internal static void Write<T>(string path, T value) =>
        File.WriteAllText(path, JsonSerializer.Serialize(value, Options));

    private static T ReadVersioned<T>(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var version = document.RootElement.TryGetProperty("schemaVersion", out var value) && value.TryGetInt32(out var number)
            ? number
            : (int?)null;
        if (version != SchemaVersion)
        {
            throw new InvalidDataException(
                $"{path} has schema version {version?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "(none)"}; this tool reads version {SchemaVersion}.");
        }

        return document.RootElement.Deserialize<T>(Options)
            ?? throw new InvalidDataException($"{path} is empty.");
    }
}
