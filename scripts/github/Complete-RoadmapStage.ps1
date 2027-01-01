#requires -Version 7.4
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [ValidateRange(1,2147483647)][int]$IssueNumber,
    [switch]$Merge
)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'Repository.Common.psm1') -Force -DisableNameChecking
$context = Get-RepositoryContext
Assert-CleanTree
if ($context.Branch -ceq $context.Base) {
    if (-not $IssueNumber) { throw 'On develop, specify -IssueNumber to resume an already merged stage.' }
    $pr = Find-StagePr $context $IssueNumber
}
else {
    $branchNumber = Get-BranchIssueNumber $context.Branch
    if ($IssueNumber -and $IssueNumber -ne $branchNumber) { throw 'IssueNumber does not match the current branch.' }
    $IssueNumber = $branchNumber
    $pr = Find-StagePr $context $IssueNumber $context.Branch
}
$issue = Get-StageIssue $context $IssueNumber
if (-not $pr) { throw 'Publish the branch and create a Draft PR first.' }
Assert-PrContract $context $issue $pr
if ($pr.state -notin @('OPEN', 'MERGED')) { throw 'PR is closed without merge. Resolve manually.' }
if ($pr.state -eq 'OPEN' -and ($context.Branch -cne $pr.headRefName -or $issue.state -ne 'OPEN')) {
    throw 'An open PR requires its checked-out feature branch and an open issue.'
}
$action = if ($Merge) { 'Validate, make ready, check CI, confirm squash merge, close issue and sync develop' } else { 'Validate, make ready, check CI (no merge)' }
if ($pr.state -eq 'MERGED') { $action = 'Verify merged PR, close issue if needed and sync develop' }
if (-not $PSCmdlet.ShouldProcess("PR #$($pr.number), issue #$IssueNumber", $action)) { return }

if ($pr.state -eq 'OPEN') {
    if (-not (Test-Path -LiteralPath 'AgenticAI.sln' -PathType Leaf)) { throw 'AgenticAI.sln not found.' }
    $validatedHead = Invoke-Git @('rev-parse', 'HEAD') -Capture
    Invoke-CheckedNative dotnet @('restore', 'AgenticAI.sln')
    Invoke-CheckedNative dotnet @('build', 'AgenticAI.sln', '--configuration', 'Release', '--no-restore')
    Invoke-CheckedNative dotnet @('test', '--solution', 'AgenticAI.sln', '--configuration', 'Release', '--no-build', '--no-restore')
    Assert-CleanTree
    if ((Invoke-Git @('rev-parse', 'HEAD') -Capture) -ne $validatedHead) { throw 'HEAD changed during validation. Retry.' }
    Invoke-Git @('push', '--set-upstream', 'origin', $context.Branch)
    $pr = Get-StagePr $context $pr.number
    Assert-PrContract $context $issue $pr
    if ($pr.state -ne 'OPEN' -or $pr.headRefOid -ne $validatedHead) { throw 'PR state or head changed. Retry after GitHub updates.' }
    if ($pr.isDraft) { Invoke-Gh $context @('pr', 'ready', "$($pr.number)") }
    # A nonzero exit, including absent checks or failed checks, stops the workflow.
    Invoke-Gh $context @('pr', 'checks', "$($pr.number)", '--watch', '--fail-fast')
    $checks = @(Invoke-Gh $context @('pr', 'checks', "$($pr.number)", '--json', 'name,bucket') -Capture | ConvertFrom-Json)
    # Our CI and PR title workflows must both pass; an empty/partial check set is insufficient.
    foreach ($name in @('Build and Test', 'Validate Conventional Commit title')) {
        $matching = @($checks | Where-Object { $_.name -ceq $name -or $_.name.EndsWith(" / $name", [StringComparison]::Ordinal) })
        if ($matching.Count -eq 0 -or @($matching | Where-Object { $_.bucket -ne 'pass' }).Count -gt 0) {
            throw "Expected passing check '$name' was not found. Inspect gh pr checks and retry."
        }
    }
    if (@($checks | Where-Object { $_.bucket -notin @('pass', 'skipping') }).Count -gt 0) { throw 'Not all CI checks passed.' }
    $pr = Get-StagePr $context $pr.number
    Assert-PrContract $context $issue $pr
    if ($pr.state -ne 'OPEN' -or $pr.isDraft -or $pr.headRefOid -ne $validatedHead) { throw 'PR changed during CI validation. Retry.' }
    Write-Host "PR #$($pr.number) is ready; expected CI checks passed." -ForegroundColor Green
    if (-not $Merge) { Write-Host 'Review the PR. Run again with -Merge when ready.'; return }
    $subject = "$($pr.title) (#$($pr.number))"
    $footer = New-StageFooter $IssueNumber $issue.Roadmap
    Write-Host "$subject`n`n$footer`n$($pr.url)"
    if ((Read-Host "Type MERGE #$($pr.number) to confirm") -cne "MERGE #$($pr.number)") { Write-Host 'Merge cancelled. PR remains ready for review.'; return }
    Assert-CleanTree
    if ((Invoke-Git @('rev-parse', 'HEAD') -Capture) -ne $validatedHead) { throw 'Local HEAD changed. Retry.' }
    # No admin bypass, force push, or auto-merge. The checked SHA is required.
    Invoke-GhBody $context @('pr', 'merge', "$($pr.number)", '--squash', '--delete-branch', '--subject', $subject, '--match-head-commit', $validatedHead) $footer
    $pr = Get-StagePr $context $pr.number
}

Assert-PrContract $context $issue $pr
if ($pr.state -ne 'MERGED' -or -not $pr.mergeCommit -or -not $pr.mergeCommit.oid) {
    throw 'Merge not confirmed by GitHub. Issue was not closed. If queued, retry after the merge finishes.'
}
# Feature PRs target develop, not the default branch. Close only after actual merge.
$issue = Get-StageIssue $context $IssueNumber
if ($issue.state -eq 'OPEN') {
    Invoke-Gh $context @('issue', 'close', "$IssueNumber", '--comment', "Completed $($issue.Roadmap) in PR #$($pr.number), merge commit $($pr.mergeCommit.oid), targeting $($context.Base).")
    $issue = Get-StageIssue $context $IssueNumber
    if ($issue.state -ne 'CLOSED') { throw 'Issue closure not confirmed. Retry.' }
}
$current = Invoke-Git @('branch', '--show-current') -Capture
if ($current -cnotin @($context.Base, $pr.headRefName)) { throw 'Merge is confirmed, but the current branch changed. Sync develop manually.' }
Sync-Develop $context
Write-Host "Merged PR #$($pr.number); closed issue #$IssueNumber; develop synchronized." -ForegroundColor Green
