#!/usr/bin/env pwsh

<#
.SYNOPSIS
Benchmarks Azclips builds locally, compares saved runs, and reports on a single run.

.DESCRIPTION
run <name>      Builds Release, benchmarks the working tree (or -Ref), and saves the run to
                artifacts/Benchmark/local/runs/<name>. An existing run of that name is replaced
                only after the new run completes. It does not create a report.
compare <a> <b> Compares two saved runs (a is the reference) and opens an HTML report from
                artifacts/Benchmark/local/reports. It never builds the product or runs benchmarks.
open <name>     Opens an HTML report of one saved run from artifacts/Benchmark/local/reports.
                It never builds the product or runs benchmarks.

Benchmarks measure client overhead only: HTTP is stubbed and authentication comes from a seeded
cache. See tests/Benchmark/README.md.

.EXAMPLE
.\tools\Perf\perf.ps1 run before -Ref main

.EXAMPLE
.\tools\Perf\perf.ps1 run after -Platform CLI -Extension Resources -Benchmark ListResourceGroups

.EXAMPLE
.\tools\Perf\perf.ps1 compare before after

.EXAMPLE
.\tools\Perf\perf.ps1 open after
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [ValidateSet('run', 'compare', 'open')]
    [string]$Command,

    [Parameter(Mandatory, Position = 1)]
    [string]$First,

    [Parameter(Position = 2)]
    [string]$Second,

    [string]$Ref,

    [ValidateSet('CLI', 'PS')]
    [string]$Platform,

    [string]$Extension,

    [string]$Benchmark
)

# Measurement counts for local runs. Edit by hand; without them, each class keeps its [MeasurementCounts].
$WarmupCount = 10
$IterationCount = 10

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Perf.Functions.ps1')

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$store = Join-Path $repoRoot 'artifacts/Benchmark/local'
$runsRoot = Join-Path $store 'runs'
$toolProject = Join-Path $PSScriptRoot 'Azclips.Perf.Tool/Azclips.Perf.Tool.csproj'

function Invoke-PerfTool([string[]]$Arguments) {
    & dotnet run --project $toolProject -c Release --verbosity quiet -- @Arguments | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "Azclips.Perf.Tool $($Arguments[0]) failed (exit $LASTEXITCODE)."
    }
}

function Get-SdkVersion([string]$SourceRoot) {
    Push-Location -LiteralPath $SourceRoot
    try {
        (& dotnet --version | Select-Object -Last 1).Trim()
    }
    finally {
        Pop-Location
    }
}

function New-PerfReportPath([string]$Stem) {
    $reports = Join-Path $store 'reports'
    New-Item -ItemType Directory -Force -Path $reports | Out-Null
    Join-Path $reports ('{0}-{1}.html' -f $Stem, (Get-Date -Format 'yyyyMMdd-HHmmss'))
}

function Invoke-Run {
    if ($Second) {
        throw "run takes one name; got '$First' and '$Second'."
    }
    Assert-PerfRunName $First
    $name = $First
    $selection = [ordered]@{
        platform  = if ($Platform) { $Platform.ToUpperInvariant() } else { $null }
        # The host treats ALL as unfiltered; record it as null so the comparison tool sees it the same way.
        extension = if ($Extension -and $Extension -ne 'ALL') { $Extension } else { $null }
        benchmark = if ($Benchmark) { $Benchmark } else { $null }
    }

    $source = Resolve-PerfSource -RepoRoot $repoRoot -Ref $Ref
    New-Item -ItemType Directory -Force -Path $runsRoot | Out-Null
    $partial = New-PerfPartialRun -RunsRoot $runsRoot -Name $name
    $logs = Join-Path $partial 'logs'
    $sourceRoot = $repoRoot
    $worktree = $null
    $completed = $false

    try {
        if ($source.kind -eq 'ref') {
            $worktree = New-PerfWorktree -RepoRoot $repoRoot -Commit $source.commit
            $sourceRoot = $worktree
            Write-Host "[perf] Benchmarking $($source.commit) ($Ref) in $worktree"
        }
        else {
            $dirtyNote = if ($source.dirty) { ' with uncommitted changes' } else { '' }
            Write-Host "[perf] Benchmarking the working tree at $($source.commit)$dirtyNote"
        }

        if (-not (Test-PerfHostSupport $sourceRoot)) {
            throw "$($source.commit.Substring(0, 8)) predates local perf support (its benchmark host has no --list-cases). Pick a newer commit."
        }

        $buildLog = Join-Path $logs 'build.log'
        Write-Host "[perf] Building Release (log: $buildLog)"
        $code = Invoke-Logged -LogPath $buildLog -WorkingDirectory $sourceRoot -FilePath 'dotnet' -Quiet `
            -Arguments @('build', 'azclips.slnx', '-c', 'Release', '-p:CopilotSkipCliDownload=true')
        if ($code -ne 0) {
            throw "Release build failed (exit $code). See $buildLog"
        }

        $hostDll = Join-Path $sourceRoot 'artifacts/Release/Benchmark/Benchmark.dll'
        $filters = @()
        if ($selection.platform) { $filters += @('--product', $selection.platform) }
        if ($selection.extension) { $filters += @('--extension', $selection.extension) }
        if ($selection.benchmark) { $filters += @('--benchmark', $selection.benchmark) }
        $counts = @('--warmup-count', "$WarmupCount", '--iteration-count', "$IterationCount")

        # --list rides along: a host that predates --list-cases only lists its classes instead of running the suite.
        $casesPath = Join-Path $partial 'cases.json'
        $code = Invoke-Logged -LogPath (Join-Path $logs 'list-cases.log') -WorkingDirectory $sourceRoot -FilePath 'dotnet' `
            -Arguments (@($hostDll, '--list-cases', $casesPath, '--list') + $filters + $counts)
        if ($code -ne 0) {
            throw "The benchmark selection is invalid (exit $code); see the message above."
        }
        if (-not (Test-Path -LiteralPath $casesPath)) {
            throw "$($source.commit.Substring(0, 8)) predates local perf support (its benchmark host wrote no case list)."
        }

        Write-Host "[perf] Running benchmarks ($WarmupCount warmup, $IterationCount measured)"
        $hostExit = Invoke-Logged -LogPath (Join-Path $logs 'host.log') -WorkingDirectory $sourceRoot -FilePath 'dotnet' `
            -Arguments (@($hostDll, '--artifacts', (Join-Path $partial 'bdn')) + $filters + $counts)

        $contextPath = Join-Path $partial 'context.json'
        [ordered]@{
            name         = $name
            createdAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
            source       = $source
            build        = [ordered]@{ configuration = 'Release'; sdkVersion = (Get-SdkVersion $sourceRoot); log = 'logs/build.log' }
            selection    = $selection
            hostExitCode = $hostExit
        } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $contextPath -Encoding utf8NoBOM

        Invoke-PerfTool @('normalize', '--context', $contextPath, '--cases', $casesPath, '--run', $partial)

        $final = Publish-PerfRun -RunsRoot $runsRoot -Name $name
        $completed = $true

        $run = Get-Content -Raw -LiteralPath (Join-Path $final 'run.json') | ConvertFrom-Json
        $cases = @($run.cases)
        $unsuccessful = @($cases | Where-Object { $_.outcome -ne 'succeeded' })
        Write-Host "[perf] Saved '$name' to $final"
        Write-Host "[perf] $($cases.Count) expected, $($cases.Count - $unsuccessful.Count) succeeded, $($unsuccessful.Count) failed or not run"
        foreach ($case in $unsuccessful) {
            Write-Host "  - $($case.id): $($case.outcome) - $($case.reason)"
        }
        if ($unsuccessful.Count -eq 0 -and $hostExit -ne 0) {
            Write-Warning "The benchmark host exited $hostExit although every case succeeded. See $(Join-Path $final 'logs/host.log')"
        }
        return [int]($unsuccessful.Count -gt 0)
    }
    finally {
        if ($worktree) {
            if ($completed) {
                # The run is already published, so a cleanup failure (e.g. a file lock) must not change its exit code.
                try {
                    Remove-PerfWorktree -RepoRoot $repoRoot -Path $worktree
                }
                catch {
                    Write-Warning "Could not remove the worktree $worktree; delete it manually: $($_.Exception.Message)"
                }
            }
            else {
                Write-Host "[perf] Kept $worktree for inspection."
            }
        }
    }
}

function Invoke-Compare {
    if (-not $Second) {
        throw 'compare takes two run names: compare <before> <after>.'
    }
    if ($Ref -or $Platform -or $Extension -or $Benchmark) {
        throw 'compare takes no -Ref, -Platform, -Extension or -Benchmark.'
    }
    foreach ($runName in $First, $Second) {
        Assert-PerfRunExists -RunsRoot $runsRoot -Name $runName
    }

    $output = New-PerfReportPath "$First-vs-$Second"
    Invoke-PerfTool @('compare', '--before', (Join-Path $runsRoot $First), '--after', (Join-Path $runsRoot $Second), '--out', $output)
    Write-Host "[perf] Report: $output"
    Open-PerfReport $output
    0
}

function Invoke-Open {
    if ($Second) {
        throw "open takes one run name; got '$First' and '$Second'."
    }
    if ($Ref -or $Platform -or $Extension -or $Benchmark) {
        throw 'open takes no -Ref, -Platform, -Extension or -Benchmark.'
    }
    Assert-PerfRunExists -RunsRoot $runsRoot -Name $First

    $output = New-PerfReportPath $First
    Invoke-PerfTool @('report', '--run', (Join-Path $runsRoot $First), '--out', $output)
    Write-Host "[perf] Report: $output"
    Open-PerfReport $output
    0
}

$exitCode = switch ($Command) {
    'run' { Invoke-Run }
    'compare' { Invoke-Compare }
    'open' { Invoke-Open }
}
exit $exitCode
