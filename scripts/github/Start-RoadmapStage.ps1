#requires -Version 7.4
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [Parameter(Mandatory)][ValidatePattern('^(\d{2}\.\d+|DEV-\d+)$')][string]$Roadmap,
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$Title,
    [Parameter(Mandatory)][ValidatePattern('^[a-z0-9]+(-[a-z0-9]+)*$')][string]$Slug,
    [ValidateSet('feature', 'bug', 'research', 'docs', 'test', 'chore')][string]$Type = 'feature',
    [Parameter(Mandatory)][ValidateSet('api', 'llm', 'agents', 'workflows', 'rag', 'knowledge', 'infrastructure', 'docs')][string]$Area,
    [ValidateSet('P0', 'P1', 'P2')][string]$Priority = 'P1',
    [Parameter(Mandatory)][string]$Milestone,
    [string]$BodyFile
)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'Repository.Common.psm1') -Force -DisableNameChecking

$context = Get-RepositoryContext
Assert-CleanTree
$issueTitle = "[$Roadmap] $Title"
$null = Get-StageIdFromTitle $issueTitle
$labels = @("type: $($Type.ToLowerInvariant())", "area: $($Area.ToLowerInvariant())", "priority: $Priority")
$issue = Find-StageIssue $context $Roadmap
if ($issue) {
    if ($issue.state -ne 'OPEN' -or $issue.title -cne $issueTitle) { throw "Issue #$($issue.number) already exists with a different title or is closed." }
    $names = @($issue.labels | ForEach-Object { $_.name })
    foreach ($label in $labels) { if ($label -notin $names) { throw "Existing issue is missing '$label'. Correct its metadata before retrying." } }
    if (-not $issue.milestone -or $issue.milestone.title -ne $Milestone) { throw 'Existing issue milestone differs.' }
    $branch = New-WorkBranchName $Type $issue.number $Slug
    if ($context.Branch -cnotin @($context.Base, $branch)) { throw "Switch to $($context.Base) or $branch first." }
}
elseif ($context.Branch -cne $context.Base) { throw "Start new stages from $($context.Base)." }

if ($BodyFile) {
    $details = Get-Content -LiteralPath $BodyFile -Raw
    if ([string]::IsNullOrWhiteSpace($details)) { throw 'Issue body file is empty.' }
}
else {
    $details = @"
## Objective

$Title

## Scope and acceptance

- [ ] Implement the agreed stage scope.
- [ ] Verify automated tests and manual acceptance.
- [ ] Update documentation and record limitations.
"@
}
$body = "$($details.Trim())`n`nRoadmap: $Roadmap"
if (-not $PSCmdlet.ShouldProcess("$($context.Repository) $issueTitle", 'Create or resume issue and linked development branch')) { return }

if ($context.Branch -ceq $context.Base) { Sync-Develop $context }
if (-not $issue) {
    $arguments = @('issue', 'create', '--title', $issueTitle, '--milestone', $Milestone)
    foreach ($label in $labels) { $arguments += @('--label', $label) }
    $url = Invoke-GhBody $context $arguments $body -Capture
    if ($url -notmatch "^https://github\.com/$([regex]::Escape($context.Repository))/issues/([1-9]\d*)$") { throw 'Unexpected issue URL. Re-run Start to discover the created issue.' }
    $number = [int]$Matches[1]
    $issue = Get-StageIssue $context $number
}
$branch = New-WorkBranchName $Type $issue.number $Slug
# Never recreate or reset an existing branch. Check that the existing remote branch is linked to this issue.
$remoteBranches = Invoke-Git @('ls-remote', '--heads', 'origin', "refs/heads/*/$($issue.number)-*") -Capture
$existingBranches = @($remoteBranches -split '\r?\n' | Where-Object { $_ } | ForEach-Object { ($_ -split '\s+')[1] })
if (@($existingBranches | Where-Object { $_ -cne "refs/heads/$branch" }).Count -gt 0) {
    throw "Another remote work branch already exists for issue #$($issue.number). Use its original slug and type."
}
$remote = "refs/heads/$branch" -cin $existingBranches
$local = Invoke-Git @('for-each-ref', '--format=%(refname)', "refs/heads/$branch") -Capture
if ($remote) {
    $linked = Invoke-Gh $context @('issue', 'develop', "$($issue.number)", '--list') -Capture
    $linked = [Uri]::UnescapeDataString($linked)
    if ($linked -notmatch "(?im)^$([regex]::Escape($branch))\s+https://github\.com/$([regex]::Escape($context.Repository))/tree/$([regex]::Escape($branch))\s*$") {
        throw "Remote branch $branch exists but its issue link could not be verified. Inspect gh issue develop --list."
    }
    Invoke-Git @('fetch', 'origin', "refs/heads/${branch}:refs/remotes/origin/$branch")
    if ($local) { Invoke-Git @('switch', $branch); Invoke-Git @('merge', '--ff-only', "origin/$branch") }
    else { Invoke-Git @('switch', '--track', "origin/$branch") }
}
else {
    if ($local) { throw "Local branch $branch exists but is not published. Resolve it manually." }
    Invoke-Gh $context @('issue', 'develop', "$($issue.number)", '--base', $context.Base, '--name', $branch, '--checkout')
}
$actualBranch = Invoke-Git @('branch', '--show-current') -Capture
if ($actualBranch -cne $branch) { throw "Expected $branch; actual branch is $actualBranch." }
Write-Host "Issue #$($issue.number): $($issue.url)" -ForegroundColor Green
Write-Host "Branch: $branch | Roadmap: $Roadmap"
Write-Host 'Commit at least one change, then run Publish-RoadmapStage to create a Draft PR.'
