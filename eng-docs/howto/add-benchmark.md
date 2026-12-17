# Authoring a benchmark

This walkthrough adds benchmarks for a new extension. This guide assumes that the extension has already implemented the related commands which are looking to be benchmarked.

For guidance on extension development. Please refer to [extension development guide](Extension-Development-Guide.md).

## 1. Prepare the directories

Prepare the `Benchmark` directory as set out in the provided structure below. The necessary files and directories that need to be created have been marked with `(New)`

```text
.
├── src\
│   ├── Extensions\
│   │   └── <ExtensionName>\
│   │       └── Extensions.<ExtensionName>.csproj
│   └── PS\
│       └── <ExtensionName>\
│           ├── Cmdlets.<ExtensionName>.csproj
│           └── <ExtensionName>.psd1
└── tests\
    └── Benchmark\
        ├── Benchmark.csproj
        ├── CLI\
        │   └── <ExtensionName>Benchmarks.cs   (New)
        ├── PS\
        │   └── <ExtensionName>Benchmarks.cs   (New)
        └── Fixtures\
            └── <extensionName>\              (New directory)
                └── get<ExtensionName>.json   (New)
```

## 2. Reference the projects

Add the extension reference to the existing project-reference `<ItemGroup>` in
[`tests\Benchmark\Benchmark.csproj`](../../tests/Benchmark/Benchmark.csproj):

```xml
<ProjectReference Include="..\..\src\Extensions\<ExtensionName>\Extensions.<ExtensionName>.csproj" />
```

## 3. Add the CLI benchmark

Create `tests\Benchmark\CLI\<ExtensionName>Benchmarks.cs`:

```csharp
using BenchmarkDotNet.Attributes;

namespace Benchmark.CLI;

[BenchmarkExtension("<ExtensionName>")]
public class <ExtensionName>Benchmarks : CLIBenchmarkBase
{
    [Benchmark(Description = "CLI: Get <extensionName>")]
    public int Get<ExtensionName>() =>
        RunCli("<extensionName>", "show",
            "--name", "bench-<extensionName>",
            "--resource-group", "bench-rg",
            "--subscription-id", SubscriptionId);
}
```

`[BenchmarkExtension("<ExtensionName>")]` identifies the extension to stage and selects its CI
suite. `RunCli` fails the benchmark if the command returns a nonzero exit code.

## 4. Add the PowerShell benchmark

Create `tests\Benchmark\PS\<ExtensionName>Benchmarks.cs`:

```csharp
using BenchmarkDotNet.Attributes;

namespace Benchmark.PS;

[BenchmarkExtension("<ExtensionName>")]
public class <ExtensionName>Benchmarks : PSBenchmarkBase
{
    [Benchmark(Description = "PS: Get <extensionName>")]
    public object? Get<ExtensionName>() =>
        RunPowerShellCommand("Get-Az<ExtensionName>",
            ("SubscriptionId", SubscriptionId),
            ("ResourceGroupName", "bench-rg"),
            ("Name", "bench-<extensionName>"));
}
```

The base class stages `<ExtensionName>.psd1`, imports it before measurement, and fails on
PowerShell errors. Keep the extension attribute, method name, and inputs consistent
across both products. Match descriptions after `CLI: ` / `PS: ` so the two products read consistently in reports.

## 5. HTTP fixtures

Create `tests\Benchmark\Fixtures\<extensionName>\<camelCaseBenchmarkName>.json`with the response both commands need. Substitute your ARM resource provider and resource type below:

The fixture contains every HTTP response needed for the command to run end to end.
Each key identifies a request by method and path; its value is the response body returned
at runtime instead of calling Azure. Hosts and `api-version` are ignored, but other query
parameters must match. Entries are matched by key, not by their order in the file.

There are two common cases.

### Processor-backed commands

Processor-backed commands typically target one API operation, so a simple get usually
needs only one response body. Substitute your ARM resource provider and resource type:

```json
{
  "GET /<Provider>/<resourceType>/bench-<extensionName>": {
    "id": "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/bench-rg/providers/<Provider>/<resourceType>/bench-<extensionName>",
    "name": "bench-<extensionName>",
    "type": "<Provider>/<resourceType>",
    "location": "eastus",
    "properties": { "provisioningState": "Succeeded" }
  }
}
```

Pagination or long-running operations can require additional responses even for a
processor-backed command. Include those follow-up requests too.

### Orchestrator-backed commands

Orchestrator-backed commands combine several API operations, often creating dependent
resources before the requested resource. Keep all their responses in the **same fixture**,
not a separate fixture for each resource.

For example, an illustrative create command might create a dependency, read it back to
confirm completion, then create the main resource using its ID:

```json
{
  "PUT /<Provider>/<dependencyType>/bench-dependency": {
    "id": "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/bench-rg/providers/<Provider>/<dependencyType>/bench-dependency",
    "name": "bench-dependency",
    "location": "eastus",
    "properties": { "provisioningState": "Succeeded" }
  },
  "GET /<Provider>/<dependencyType>/bench-dependency": {
    "id": "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/bench-rg/providers/<Provider>/<dependencyType>/bench-dependency",
    "name": "bench-dependency",
    "location": "eastus",
    "properties": { "provisioningState": "Succeeded" }
  },
  "PUT /<Provider>/<resourceType>/bench-<extensionName>": {
    "id": "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/bench-rg/providers/<Provider>/<resourceType>/bench-<extensionName>",
    "name": "bench-<extensionName>",
    "location": "eastus",
    "properties": {
      "provisioningState": "Succeeded",
      "dependency": {
        "id": "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/bench-rg/providers/<Provider>/<dependencyType>/bench-dependency"
      }
    }
  }
}
```

Replace these illustrative paths and properties with the requests and response shapes
your orchestrator actually uses. A `PUT` and a `GET` of the same resource need separate
entries because their methods differ. Repeated requests with the same key reuse the
same response; fixtures do not describe a sequence of changing responses.

For a real example, see the
[VM creation fixture](../../tests/Benchmark/Fixtures/compute/createVirtualMachine.json),
which includes virtual-network, network-security-group, public-IP, network-interface,
and VM responses.

See [fixture matching rules](../spec/benchmark-workflows.md#http-fixtures) for details.

## 6. Build and run

From the repository root:

```powershell
dotnet build azclips.slnx -c Release

# Confirm both classes are discovered
dotnet run -c Release --project tests\Benchmark\Benchmark.csproj -- --list --extension "<ExtensionName>"

# Run both products
dotnet run -c Release --project tests\Benchmark\Benchmark.csproj -- --extension "<ExtensionName>"
```

Check that discovery lists both classes and the run finishes with `PASS`.
Results are under `artifacts\Benchmark\<timestamp>`.

For other run options, see the [Benchmark README](../../tests/Benchmark/README.md).
For data-plane authentication scopes or measurement internals, see
[How benchmarks work](../spec/benchmark-workflows.md).
