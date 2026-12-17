# Helpers for tools/Perf/perf.ps1, kept separate so tests/Perf.Tests can dot-source them.

Set-StrictMode -Version Latest

function Assert-PerfRunName {
    param([string]$Name)

    if ([string]::IsNullOrEmpty($Name) -or $Name -notmatch '^[A-Za-z0-9_][A-Za-z0-9_.-]*$') {
        throw "Run name '$Name' is invalid. Use letters, digits, '-', '_' and '.', starting with a letter, digit or '_'."
    }
}

function Invoke-Git {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)][string[]]$Arguments
    )

    # Continue: git writes progress to stderr, which must not become a terminating error.
    $ErrorActionPreference = 'Continue'
    $all = @(& git -C $RepoRoot @Arguments 2>&1)
    if ($LASTEXITCODE -ne 0) {
        throw "git $($Arguments -join ' ') failed (exit $LASTEXITCODE): $(($all | ForEach-Object { "$_" }) -join [Environment]::NewLine)"
    }
    # Only stdout is returned; stderr (warnings, progress) must not be mistaken for output such as paths.
    $all | Where-Object { $_ -isnot [Management.Automation.ErrorRecord] } | ForEach-Object { "$_" }
}

function Get-DirtyIdentity {
    param([Parameter(Mandatory)][string]$RepoRoot)

    $quiet = @('-c', 'core.quotePath=false')
    $tracked = @(Invoke-Git $RepoRoot ($quiet + @('diff', '--name-only', 'HEAD')) | Where-Object { $_ })
    $untracked = @(Invoke-Git $RepoRoot ($quiet + @('ls-files', '--others', '--exclude-standard')) | Where-Object { $_ } | Sort-Object -CaseSensitive)
    $changed = @(@($tracked) + @($untracked) | Sort-Object -Unique -CaseSensitive)
    if ($changed.Count -eq 0) {
        return [pscustomobject]@{ Dirty = $false; Hash = $null; ChangedPaths = @() }
    }

    $diffFile = [IO.Path]::GetTempFileName()
    $sha = [Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA256)
    try {
        Invoke-Git $RepoRoot @('diff', '--binary', 'HEAD', "--output=$diffFile") | Out-Null
        $sha.AppendData([IO.File]::ReadAllBytes($diffFile))
        foreach ($path in $untracked) {
            $sha.AppendData([Text.Encoding]::UTF8.GetBytes("`0$path`0"))
            $full = Join-Path $RepoRoot $path
            # An untracked nested repository is listed as 'dir/'; it stays in the changed paths but has no content to hash.
            if (Test-Path -LiteralPath $full -PathType Leaf) {
                $sha.AppendData([IO.File]::ReadAllBytes($full))
            }
        }
        $hash = 'sha256:' + [Convert]::ToHexString($sha.GetHashAndReset()).ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
        Remove-Item -LiteralPath $diffFile -ErrorAction SilentlyContinue
    }

    [pscustomobject]@{ Dirty = $true; Hash = $hash; ChangedPaths = $changed }
}

function Resolve-PerfSource {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [string]$Ref
    )

    if (-not $Ref) {
        $commit = (Invoke-Git $RepoRoot @('rev-parse', 'HEAD') | Select-Object -Last 1).Trim()
        $dirty = Get-DirtyIdentity -RepoRoot $RepoRoot
        return [pscustomobject]@{
            kind = 'workingTree'; requestedRef = $null; commit = $commit
            dirty = $dirty.Dirty; dirtyHash = $dirty.Hash; changedPaths = @($dirty.ChangedPaths)
        }
    }

    if ($Ref -eq 'main') {
        try {
            Invoke-Git $RepoRoot @('fetch', '--quiet', 'origin', 'main') | Out-Null
        }
        catch {
            throw "Could not fetch origin/main: $($_.Exception.Message)"
        }
        $commit = (Invoke-Git $RepoRoot @('rev-parse', '--verify', 'FETCH_HEAD^{commit}') | Select-Object -Last 1).Trim()
    }
    else {
        try {
            $commit = (Invoke-Git $RepoRoot @('rev-parse', '--verify', '--quiet', "$Ref^{commit}") | Select-Object -Last 1).Trim()
        }
        catch {
            throw "Revision '$Ref' was not found in this repository. Fetch it first, then retry."
        }
    }

    [pscustomobject]@{
        kind = 'ref'; requestedRef = $Ref; commit = $commit
        dirty = $false; dirtyHash = $null; changedPaths = @()
    }
}

function Remove-PerfWorktree {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)][string]$Path
    )

    if (Test-Path -LiteralPath $Path) {
        try {
            Invoke-Git $RepoRoot @('worktree', 'remove', '--force', $Path) | Out-Null
        }
        catch {
            # Not a registered worktree (or git could not remove it): delete the directory directly.
        }
        if (Test-Path -LiteralPath $Path) {
            Remove-Item -LiteralPath $Path -Recurse -Force
        }
    }
    Invoke-Git $RepoRoot @('worktree', 'prune') | Out-Null
}

function New-PerfWorktree {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)][string]$Commit,
        [string]$Root = (Join-Path ([IO.Path]::GetTempPath()) 'azclips-perf')
    )

    $path = Join-Path $Root $Commit.Substring(0, 8)
    Remove-PerfWorktree -RepoRoot $RepoRoot -Path $path
    New-Item -ItemType Directory -Force -Path $Root | Out-Null
    Invoke-Git $RepoRoot @('worktree', 'add', '--detach', $path, $Commit) | Out-Null
    $path
}

function Test-PerfHostSupport {
    param([Parameter(Mandatory)][string]$SourceRoot)

    $program = Join-Path $SourceRoot 'tests/Benchmark/Program.cs'
    [bool]((Test-Path -LiteralPath $program) -and (Select-String -LiteralPath $program -SimpleMatch -Quiet -Pattern '"--list-cases"'))
}

function New-PerfPartialRun {
    param(
        [Parameter(Mandatory)][string]$RunsRoot,
        [Parameter(Mandatory)][string]$Name
    )

    $partial = Join-Path $RunsRoot ".$Name.partial"
    if (Test-Path -LiteralPath $partial) {
        Remove-Item -LiteralPath $partial -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path (Join-Path $partial 'logs') | Out-Null
    $partial
}

function Publish-PerfRun {
    param(
        [Parameter(Mandatory)][string]$RunsRoot,
        [Parameter(Mandatory)][string]$Name
    )

    $partial = Join-Path $RunsRoot ".$Name.partial"
    $final = Join-Path $RunsRoot $Name
    $old = Join-Path $RunsRoot ".$Name.old"

    if (Test-Path -LiteralPath $old) {
        Remove-Item -LiteralPath $old -Recurse -Force
    }
    if (Test-Path -LiteralPath $final) {
        [IO.Directory]::Move($final, $old)
    }
    try {
        [IO.Directory]::Move($partial, $final)
    }
    catch {
        if (Test-Path -LiteralPath $old) {
            [IO.Directory]::Move($old, $final)
        }
        throw
    }
    if (Test-Path -LiteralPath $old) {
        Remove-Item -LiteralPath $old -Recurse -Force
    }
    $final
}

function Get-PerfRunNames {
    param([Parameter(Mandatory)][string]$RunsRoot)

    if (-not (Test-Path -LiteralPath $RunsRoot)) {
        return @()
    }
    @(Get-ChildItem -LiteralPath $RunsRoot -Directory |
        Where-Object { -not $_.Name.StartsWith('.') -and (Test-Path -LiteralPath (Join-Path $_.FullName 'run.json')) } |
        Sort-Object Name |
        ForEach-Object Name)
}

function Assert-PerfRunExists {
    param(
        [Parameter(Mandatory)][string]$RunsRoot,
        [Parameter(Mandatory)][string]$Name
    )

    Assert-PerfRunName $Name
    $available = @(Get-PerfRunNames -RunsRoot $RunsRoot)
    if ($available -notcontains $Name) {
        $list = if ($available.Count -gt 0) { $available -join ', ' } else { '(none)' }
        throw "No saved run named '$Name'. Available runs: $list."
    }
}

function Invoke-Logged {
    param(
        [Parameter(Mandatory)][string]$LogPath,
        [Parameter(Mandatory)][string]$WorkingDirectory,
        [Parameter(Mandatory)][string]$FilePath,
        [Parameter(Mandatory)][string[]]$Arguments,
        [switch]$Quiet
    )

    $ErrorActionPreference = 'Continue'
    Push-Location -LiteralPath $WorkingDirectory
    try {
        if ($Quiet) {
            & $FilePath @Arguments *> $LogPath
        }
        else {
            & $FilePath @Arguments 2>&1 | ForEach-Object { "$_" } | Tee-Object -FilePath $LogPath | Out-Host
        }
        $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
}

function Open-PerfReport {
    param([Parameter(Mandatory)][string]$Path)

    if ($IsWindows) {
        Invoke-Item -LiteralPath $Path
    }
    elseif ($IsMacOS) {
        & open $Path
    }
    else {
        & xdg-open $Path
    }
}
