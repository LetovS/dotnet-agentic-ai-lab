# Shared, repository-specific workflow helpers. PowerShell 7.4+.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:BASE_BRANCH = 'develop'
$script:STAGE_PATTERN = '(?:\d{2}\.\d+|DEV-\d+)'
$script:BRANCH_PATTERN = '^(?<kind>feat|fix|refactor|test|docs|chore|research)/(?<issue>[1-9]\d*)-[a-z0-9]+(?:-[a-z0-9]+)*$'
$script:TYPES = @('feat', 'fix', 'refactor', 'perf', 'test', 'docs', 'ci', 'build', 'chore', 'revert')
$script:SCOPES = @('api', 'chat', 'ollama', 'llm', 'support', 'structured-output', 'tools', 'agents', 'workflows', 'hitl', 'rag', 'knowledge', 'evaluation', 'infra', 'tests', 'docs', 'ci', 'repo')
$script:PR_FIELDS = 'number,title,body,state,isDraft,baseRefName,headRefName,headRefOid,isCrossRepository,url,mergeCommit'

function Invoke-CheckedNative {
    param(
        [Parameter(Mandatory)][string]$Command,
        [Parameter(Mandatory)][string[]]$Arguments,
        [switch]$Capture
    )
    # Handle exit codes explicitly, regardless of the caller's preference.
    $PSNativeCommandUseErrorActionPreference = $false
    if ($Capture) {
        $output = & $Command @Arguments
        $exitCode = $LASTEXITCODE
    }
    else {
        & $Command @Arguments | Out-Host
        $exitCode = $LASTEXITCODE
    }
    if ($exitCode -ne 0) {
        throw "$Command $($Arguments[0]) failed (exit code $exitCode). Fix the error and retry; no later steps were run."
    }
    if ($Capture) { return ($output -join "`n").Trim() }
}

function Invoke-Git {
    param([Parameter(Mandatory)][string[]]$Arguments, [switch]$Capture)
    Invoke-CheckedNative -Command git -Arguments $Arguments -Capture:$Capture
}

function Invoke-Gh {
    param([Parameter(Mandatory)]$Context, [Parameter(Mandatory)][string[]]$Arguments, [switch]$Capture)
    Invoke-CheckedNative -Command gh -Arguments ($Arguments + @('--repo', "github.com/$($Context.Repository)")) -Capture:$Capture
}

function Invoke-GhBody {
    param([Parameter(Mandatory)]$Context, [Parameter(Mandatory)][string[]]$Arguments, [Parameter(Mandatory)][string]$Body, [switch]$Capture)
    # A body file preserves Markdown, quotes and newlines on Windows too.
    $path = [IO.Path]::GetTempFileName()
    try {
        [IO.File]::WriteAllText($path, $Body, [Text.UTF8Encoding]::new($false))
        Invoke-Gh -Context $Context -Arguments ($Arguments + @('--body-file', $path)) -Capture:$Capture
    }
    finally { [IO.File]::Delete($path) }
}

function ConvertTo-GitHubRepository {
    param([Parameter(Mandatory)][string]$RemoteUrl)
    if ($RemoteUrl -notmatch '^(?:https://github\.com/|git@github\.com:|ssh://git@github\.com/)(?<repository>[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+?)(?:\.git)?/?$') {
        throw 'origin must be an HTTPS or SSH github.com repository.'
    }
    return $Matches.repository
}

function Get-RepositoryContext {
    foreach ($tool in @('git', 'gh')) {
        if (-not (Get-Command $tool -CommandType Application -ErrorAction SilentlyContinue)) {
            throw "$tool is required. Install it and ensure it is on PATH."
        }
    }
    $root = Invoke-Git @('rev-parse', '--show-toplevel') -Capture
    if ((Resolve-Path -LiteralPath $root).Path -ne (Get-Location).Path) {
        throw 'Run this script from the repository root.'
    }
    foreach ($state in @('rebase-merge', 'rebase-apply', 'MERGE_HEAD', 'CHERRY_PICK_HEAD', 'REVERT_HEAD', 'sequencer', 'BISECT_LOG')) {
        $statePath = Invoke-Git @('rev-parse', '--git-path', $state) -Capture
        if (Test-Path -LiteralPath $statePath) { throw "Git operation in progress: $state. Finish or abort it first." }
    }
    $repository = ConvertTo-GitHubRepository (Invoke-Git @('remote', 'get-url', 'origin') -Capture)
    $pushUrls = (Invoke-Git @('remote', 'get-url', '--push', '--all', 'origin') -Capture) -split '\r?\n'
    if ($pushUrls.Count -ne 1 -or (ConvertTo-GitHubRepository $pushUrls[0]) -ne $repository) {
        throw 'origin fetch and push must point to the same GitHub repository.'
    }
    $branch = Invoke-Git @('branch', '--show-current') -Capture
    if (-not $branch) { throw 'Detached HEAD is not supported.' }
    return [pscustomobject]@{ Repository = $repository; Branch = $branch; Base = $script:BASE_BRANCH }
}

function Assert-CleanTree {
    if (Invoke-Git @('status', '--porcelain=v1', '--untracked-files=all') -Capture) {
        throw 'Working tree is not clean. Commit or stash your changes first.'
    }
}

function Get-BranchIssueNumber {
    param([Parameter(Mandatory)][string]$Branch)
    if ($Branch -cnotmatch $script:BRANCH_PATTERN) { throw "Unsupported work branch: $Branch." }
    return [int]$Matches.issue
}

function New-WorkBranchName {
    param([Parameter(Mandatory)][string]$Type, [Parameter(Mandatory)][int]$IssueNumber, [Parameter(Mandatory)][string]$Slug)
    $Type = $Type.ToLowerInvariant()
    $prefix = switch ($Type) { feature { 'feat' }; bug { 'fix' }; default { $Type } }
    $name = "$prefix/$IssueNumber-$Slug"
    $null = Get-BranchIssueNumber $name
    return $name
}

function Get-StageIdFromTitle {
    param([Parameter(Mandatory)][string]$Title)
    if ($Title -cnotmatch "^\[(?<stage>$script:STAGE_PATTERN)\] .+\z") {
        throw 'Issue title must use [01.6] Title or [DEV-01] Title.'
    }
    return $Matches.stage
}

function Assert-StageStep {
    param([Parameter(Mandatory)][string]$Stage, [Parameter(Mandatory)][string]$Step)
    if ($Step -cnotmatch "^$([regex]::Escape($Stage))(?:\.\d+)*\z") {
        throw "Roadmap step '$Step' does not belong to stage '$Stage'."
    }
}

function New-CommitTitle {
    param([Parameter(Mandatory)][string]$Type, [Parameter(Mandatory)][string]$Scope, [Parameter(Mandatory)][string]$Message)
    if ($Type -cnotin $script:TYPES -or $Scope -cnotin $script:SCOPES) {
        throw "Invalid Conventional Commit type or scope: $Type($Scope). See CONTRIBUTING.md."
    }
    if ($Message -match '[\r\n]' -or $Message -ne $Message.Trim() -or $Message.EndsWith('.')) {
        throw 'Use a single-line, trimmed imperative message without a trailing period.'
    }
    return "${Type}(${Scope}): $Message"
}

function Assert-CommitTitle {
    param([Parameter(Mandatory)][string]$Title)
    if ($Title -cnotmatch '^(?<type>[a-z]+)\((?<scope>[a-z-]+)\): (?<message>.+)\z') {
        throw 'Expected a Conventional Commit title: type(scope): message.'
    }
    $null = New-CommitTitle $Matches.type $Matches.scope $Matches.message
}

function New-StageFooter {
    param([Parameter(Mandatory)][ValidateRange(1,2147483647)][int]$IssueNumber, [Parameter(Mandatory)][string]$Step)
    return "Refs #$IssueNumber`nRoadmap: $Step"
}

function Get-StageIssue {
    param([Parameter(Mandatory)]$Context, [Parameter(Mandatory)][int]$IssueNumber)
    $issue = Invoke-Gh $Context @('issue', 'view', "$IssueNumber", '--json', 'number,title,state,url,labels,milestone') -Capture | ConvertFrom-Json
    $stage = Get-StageIdFromTitle $issue.title
    $issue | Add-Member -NotePropertyName Roadmap -NotePropertyValue $stage
    return $issue
}

function Find-StageIssue {
    param([Parameter(Mandatory)]$Context, [Parameter(Mandatory)][string]$Roadmap)
    # REST pagination, not eventually consistent issue search. Includes closed issues.
    $json = Invoke-CheckedNative gh @('api', '--hostname', 'github.com', "repos/$($Context.Repository)/issues?state=all&per_page=100", '--paginate', '--slurp') -Capture
    $pages = ConvertFrom-Json -InputObject $json -AsHashtable -NoEnumerate
    $items = @(foreach ($page in $pages) {
        foreach ($item in $page) {
            if (-not $item.Contains('pull_request') -and $item.title.StartsWith("[$Roadmap] ", [StringComparison]::Ordinal)) { $item }
        }
    })
    if ($items.Count -gt 1) { throw "Multiple issues for $Roadmap. Resolve the ambiguity manually." }
    if ($items.Count -eq 1) { return Get-StageIssue $Context $items[0].number }
    return $null
}

function Find-StagePr {
    param([Parameter(Mandatory)]$Context, [Parameter(Mandatory)][int]$IssueNumber, [string]$Branch)
    $arguments = @('pr', 'list', '--state', 'all', '--limit', '1000', '--json', $script:PR_FIELDS)
    $items = @(Invoke-Gh $Context $arguments -Capture | ConvertFrom-Json)
    if ($items.Count -ge 1000) { throw 'PR listing limit reached; resolve the PR manually.' }
    $candidates = @($items | Where-Object {
        -not $_.isCrossRepository -and ($_.headRefName -cmatch "^(feat|fix|refactor|test|docs|chore|research)/$IssueNumber-")
    })
    if ($candidates.Count -gt 1) { throw "Multiple PRs for issue #$IssueNumber. Resolve manually." }
    if ($candidates.Count -eq 0) { return $null }
    $pr = $candidates[0]
    if ($pr.baseRefName -cne $Context.Base) { throw "PR #$($pr.number) does not target $($Context.Base)." }
    if ($Branch -and $pr.headRefName -cne $Branch) { throw 'PR head branch mismatch.' }
    return $pr
}

function Get-StagePr {
    param([Parameter(Mandatory)]$Context, [Parameter(Mandatory)][int]$Number)
    return Invoke-Gh $Context @('pr', 'view', "$Number", '--json', $script:PR_FIELDS) -Capture | ConvertFrom-Json
}

function Assert-PrContract {
    param([Parameter(Mandatory)]$Context, [Parameter(Mandatory)]$Issue, [Parameter(Mandatory)]$Pr)
    if ($Pr.isCrossRepository -or $Pr.baseRefName -cne $Context.Base -or (Get-BranchIssueNumber $Pr.headRefName) -ne $Issue.number) {
        throw 'PR repository, branch or issue mismatch.'
    }
    Assert-CommitTitle $Pr.title
    if ($Pr.body -notmatch "(?m)^Refs #$($Issue.number)[ \t]*\r?$" -or $Pr.body -notmatch "(?m)^Roadmap: $([regex]::Escape($Issue.Roadmap))[ \t]*\r?$") {
        throw "PR #$($Pr.number) must contain Refs #$($Issue.number) and Roadmap: $($Issue.Roadmap) on separate lines."
    }
}

function Sync-Develop {
    param([Parameter(Mandatory)]$Context)
    Assert-CleanTree
    Invoke-Git @('switch', $Context.Base)
    Invoke-Git @('pull', '--ff-only', 'origin', $Context.Base)
    Invoke-Git @('fetch', '--prune', 'origin')
    $head = Invoke-Git @('rev-parse', 'HEAD') -Capture
    $remoteHead = Invoke-Git @('rev-parse', "origin/$($Context.Base)") -Capture
    if ($head -ne $remoteHead) { throw 'Local develop differs from origin/develop. Reconcile manually; no reset was performed.' }
}

Export-ModuleMember -Function Invoke-CheckedNative, Invoke-Git, Invoke-Gh, Invoke-GhBody, ConvertTo-GitHubRepository, Get-RepositoryContext, Assert-CleanTree, Get-BranchIssueNumber, New-WorkBranchName, Get-StageIdFromTitle, Assert-StageStep, New-CommitTitle, Assert-CommitTitle, New-StageFooter, Get-StageIssue, Find-StageIssue, Find-StagePr, Get-StagePr, Assert-PrContract, Sync-Develop
