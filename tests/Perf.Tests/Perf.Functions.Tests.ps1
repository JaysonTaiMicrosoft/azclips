BeforeAll {
    . "$PSScriptRoot/../../tools/Perf/Perf.Functions.ps1"

    function New-TestRepo {
        $repo = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $repo | Out-Null
        git -C $repo init --initial-branch=main --quiet
        git -C $repo config user.email 'test@example.com'
        git -C $repo config user.name 'Test'
        git -C $repo config core.autocrlf false
        Set-Content -LiteralPath (Join-Path $repo 'tracked.txt') -Value 'source'
        git -C $repo add --all
        git -C $repo commit -m 'initial' --quiet
        $repo
    }
}

Describe 'Assert-PerfRunName' {
    It 'accepts <Name>' -ForEach @(@{ Name = 'before' }, @{ Name = 'after-2' }, @{ Name = 'v1.2_x' }, @{ Name = '_tmp' }) {
        { Assert-PerfRunName $Name } | Should -Not -Throw
    }

    It 'rejects "<Name>"' -ForEach @(@{ Name = '' }, @{ Name = '.hidden' }, @{ Name = '-x' }, @{ Name = 'a/b' }, @{ Name = 'a b' }, @{ Name = 'a\b' }) {
        { Assert-PerfRunName $Name } | Should -Throw '*is invalid*'
    }
}

Describe 'Resolve-PerfSource' {
    BeforeEach {
        $script:Repo = New-TestRepo
        $script:Head = (git -C $script:Repo rev-parse HEAD).Trim()
    }

    It 'records a clean working tree' {
        $source = Resolve-PerfSource -RepoRoot $script:Repo

        $source.kind | Should -Be 'workingTree'
        $source.requestedRef | Should -BeNullOrEmpty
        $source.commit | Should -Be $script:Head
        $source.dirty | Should -BeFalse
        $source.dirtyHash | Should -BeNullOrEmpty
        @($source.changedPaths).Count | Should -Be 0
    }

    It 'identifies uncommitted and untracked changes, and the hash follows their content' {
        Set-Content -LiteralPath (Join-Path $script:Repo 'tracked.txt') -Value 'changed'
        Set-Content -LiteralPath (Join-Path $script:Repo 'new.txt') -Value 'one'

        $first = Resolve-PerfSource -RepoRoot $script:Repo
        Set-Content -LiteralPath (Join-Path $script:Repo 'new.txt') -Value 'two'
        $second = Resolve-PerfSource -RepoRoot $script:Repo

        $first.dirty | Should -BeTrue
        $first.changedPaths | Should -Be @('new.txt', 'tracked.txt')
        $first.dirtyHash | Should -Match '^sha256:[0-9a-f]{64}$'
        $second.dirtyHash | Should -Not -Be $first.dirtyHash
    }

    It 'keeps git warnings out of the changed paths' {
        git -C $script:Repo config core.autocrlf true
        [IO.File]::WriteAllText((Join-Path $script:Repo 'lf.txt'), "one`n")
        git -C $script:Repo add lf.txt 2>$null
        git -C $script:Repo commit -m 'lf' --quiet
        [IO.File]::WriteAllText((Join-Path $script:Repo 'lf.txt'), "two`n")

        $source = Resolve-PerfSource -RepoRoot $script:Repo

        $source.changedPaths | Should -Be @('lf.txt')
    }

    It 'lists an untracked nested repository without hashing it as a file' {
        $nested = Join-Path $script:Repo 'nested'
        git init --quiet $nested

        $source = Resolve-PerfSource -RepoRoot $script:Repo

        $source.dirty | Should -BeTrue
        $source.dirtyHash | Should -Match '^sha256:[0-9a-f]{64}$'
        $source.changedPaths | Should -Be @('nested/')
    }

    It 'resolves a short SHA to the full commit' {
        $short = (git -C $script:Repo rev-parse --short HEAD).Trim()

        $source = Resolve-PerfSource -RepoRoot $script:Repo -Ref $short

        $source.kind | Should -Be 'ref'
        $source.requestedRef | Should -Be $short
        $source.commit | Should -Be $script:Head
        $source.dirty | Should -BeFalse
    }

    It 'fails clearly for an unknown revision' {
        { Resolve-PerfSource -RepoRoot $script:Repo -Ref 'deadbeefdeadbeef' } | Should -Throw "*Revision 'deadbeefdeadbeef' was not found*"
    }

    It 'fails clearly when origin/main cannot be fetched' {
        { Resolve-PerfSource -RepoRoot $script:Repo -Ref 'main' } | Should -Throw '*Could not fetch origin/main*'
    }

    It 'resolves main to the commit fetched from origin, not the local branch' {
        $origin = Join-Path $TestDrive ('origin-' + [guid]::NewGuid().ToString('N'))
        git clone --bare --quiet $script:Repo $origin
        git -C $script:Repo remote add origin $origin
        Set-Content -LiteralPath (Join-Path $script:Repo 'tracked.txt') -Value 'local only'
        git -C $script:Repo commit -am 'local' --quiet

        $source = Resolve-PerfSource -RepoRoot $script:Repo -Ref 'main'

        $source.commit | Should -Be $script:Head
        $source.requestedRef | Should -Be 'main'
    }
}

Describe 'New-PerfWorktree and Remove-PerfWorktree' {
    It 'checks the commit out elsewhere without touching the checkout, then removes it' {
        $repo = New-TestRepo
        $first = (git -C $repo rev-parse HEAD).Trim()
        Set-Content -LiteralPath (Join-Path $repo 'tracked.txt') -Value 'second'
        git -C $repo commit -am 'second' --quiet
        Set-Content -LiteralPath (Join-Path $repo 'tracked.txt') -Value 'uncommitted'

        $path = New-PerfWorktree -RepoRoot $repo -Commit $first -Root (Join-Path $TestDrive 'worktrees')

        (git -C $path rev-parse HEAD).Trim() | Should -Be $first
        Get-Content -LiteralPath (Join-Path $repo 'tracked.txt') | Should -Be 'uncommitted'
        (git -C $repo branch --show-current).Trim() | Should -Be 'main'

        Remove-PerfWorktree -RepoRoot $repo -Path $path

        Test-Path -LiteralPath $path | Should -BeFalse
        @(git -C $repo worktree list).Count | Should -Be 1
    }

    It 'replaces a stale worktree for the same commit' {
        $repo = New-TestRepo
        $commit = (git -C $repo rev-parse HEAD).Trim()
        $root = Join-Path $TestDrive 'stale'
        $path = New-PerfWorktree -RepoRoot $repo -Commit $commit -Root $root
        Set-Content -LiteralPath (Join-Path $path 'leftover.txt') -Value 'x'

        $again = New-PerfWorktree -RepoRoot $repo -Commit $commit -Root $root

        $again | Should -Be $path
        Test-Path -LiteralPath (Join-Path $again 'leftover.txt') | Should -BeFalse
    }
}

Describe 'Test-PerfHostSupport' {
    It 'is <Expected> when Program.cs <Case>' -ForEach @(
        @{ Case = 'parses --list-cases'; Content = 'var path = ParseOption(args, "--list-cases");'; Expected = $true }
        @{ Case = 'predates it'; Content = 'var listMode = ParseListMode(args);'; Expected = $false }
    ) {
        $root = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path (Join-Path $root 'tests/Benchmark') | Out-Null
        Set-Content -LiteralPath (Join-Path $root 'tests/Benchmark/Program.cs') -Value $Content

        Test-PerfHostSupport $root | Should -Be $Expected
    }
}

Describe 'Publish-PerfRun' {
    BeforeEach {
        $script:Runs = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $script:Runs | Out-Null
    }

    It 'publishes a first run' {
        $partial = New-PerfPartialRun -RunsRoot $script:Runs -Name 'before'
        Set-Content -LiteralPath (Join-Path $partial 'run.json') -Value 'new'

        $final = Publish-PerfRun -RunsRoot $script:Runs -Name 'before'

        Get-Content -LiteralPath (Join-Path $final 'run.json') | Should -Be 'new'
        Test-Path -LiteralPath $partial | Should -BeFalse
        Test-Path -LiteralPath (Join-Path $final 'logs') | Should -BeTrue
    }

    It 'replaces an existing run only by swapping in the completed partial' {
        $existing = New-Item -ItemType Directory -Path (Join-Path $script:Runs 'after')
        Set-Content -LiteralPath (Join-Path $existing 'run.json') -Value 'old'
        $partial = New-PerfPartialRun -RunsRoot $script:Runs -Name 'after'
        Set-Content -LiteralPath (Join-Path $partial 'run.json') -Value 'new'

        Publish-PerfRun -RunsRoot $script:Runs -Name 'after' | Out-Null

        Get-Content -LiteralPath (Join-Path $script:Runs 'after/run.json') | Should -Be 'new'
        (Get-ChildItem -LiteralPath $script:Runs -Force | ForEach-Object Name) -join ',' | Should -Be 'after'
    }

    It 'lists only published runs' {
        foreach ($name in 'b', 'a') {
            New-Item -ItemType Directory -Path (Join-Path $script:Runs $name) | Out-Null
            Set-Content -LiteralPath (Join-Path $script:Runs "$name/run.json") -Value '{}'
        }
        New-PerfPartialRun -RunsRoot $script:Runs -Name 'c' | Out-Null

        Get-PerfRunNames -RunsRoot $script:Runs | Should -Be @('a', 'b')
    }
}

Describe 'Assert-PerfRunExists' {
    BeforeEach {
        $script:Runs = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $script:Runs | Out-Null
    }

    It 'accepts a published run' {
        New-Item -ItemType Directory -Path (Join-Path $script:Runs 'before') | Out-Null
        Set-Content -LiteralPath (Join-Path $script:Runs 'before/run.json') -Value '{}'

        { Assert-PerfRunExists -RunsRoot $script:Runs -Name 'before' } | Should -Not -Throw
    }

    It 'rejects a missing run and lists the published ones' {
        New-Item -ItemType Directory -Path (Join-Path $script:Runs 'before') | Out-Null
        Set-Content -LiteralPath (Join-Path $script:Runs 'before/run.json') -Value '{}'

        { Assert-PerfRunExists -RunsRoot $script:Runs -Name 'after' } | Should -Throw "*No saved run named 'after'. Available runs: before.*"
    }

    It 'says (none) when nothing is published' {
        { Assert-PerfRunExists -RunsRoot $script:Runs -Name 'after' } | Should -Throw '*Available runs: (none).*'
    }

    It 'rejects an invalid name before looking for it' {
        { Assert-PerfRunExists -RunsRoot $script:Runs -Name '.bad' } | Should -Throw '*is invalid*'
    }
}
