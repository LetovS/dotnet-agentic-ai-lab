#requires -Version 7.4
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$Title,
    [string]$BodyFile
)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'Repository.Common.psm1') -Force -DisableNameChecking
$context = Get-RepositoryContext
Assert-CleanTree
$number = Get-BranchIssueNumber $context.Branch
$issue = Get-StageIssue $context $number
if ($issue.state -ne 'OPEN') { throw "Issue #$number is not open." }
$pr = Find-StagePr $context $number $context.Branch
if ($pr) {
    if ($pr.state -ne 'OPEN') { throw "PR #$($pr.number) is not open. Do not create a replacement automatically." }
    Assert-PrContract $context $issue $pr
    if ($Title -and $Title -cne $pr.title) { throw 'Existing PR title differs. Edit it explicitly with gh pr edit.' }
}
elseif (-not $Title) { throw 'Supply -Title for the first Draft PR.' }
if ($Title) { Assert-CommitTitle $Title }
$body = $null
if ($BodyFile) {
    $details = Get-Content -LiteralPath $BodyFile -Raw
    if ([string]::IsNullOrWhiteSpace($details)) { throw 'PR body file is empty.' }
    $body = "$($details.Trim())`n`n$(New-StageFooter $number $issue.Roadmap)"
}
elseif (-not $pr) {
    $body = "## Summary`n`n$Title`n`n## Verification`n`n- [ ] Local build and tests`n- [ ] CI checks`n- [ ] Manual acceptance and documentation`n`n$(New-StageFooter $number $issue.Roadmap)"
}
if (-not $PSCmdlet.ShouldProcess("$($context.Repository) $($context.Branch)", 'Push branch and create or update Draft PR')) { return }
Invoke-Git @('fetch', 'origin', $context.Base)
if (-not (Invoke-Git @('diff', '--name-only', "origin/$($context.Base)...HEAD") -Capture)) {
    throw 'No file changes relative to the develop merge base. Commit work before opening a PR.'
}
Invoke-Git @('push', '--set-upstream', 'origin', $context.Branch)
if (-not $pr) {
    Invoke-GhBody $context @('pr', 'create', '--draft', '--base', $context.Base, '--head', $context.Branch, '--title', $Title) $body
    $pr = Find-StagePr $context $number $context.Branch
    if (-not $pr) { throw 'PR creation could not be verified. Re-run Publish; it will look for the existing PR.' }
}
elseif ($BodyFile) {
    Invoke-GhBody $context @('pr', 'edit', "$($pr.number)") $body
    $pr = Get-StagePr $context $pr.number
}
Assert-PrContract $context $issue $pr
Write-Host "PR #$($pr.number) | Draft: $($pr.isDraft) | $($pr.url)" -ForegroundColor Green
