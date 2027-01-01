#requires -Version 7.4
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [Parameter(Mandatory)][string]$Type,
    [Parameter(Mandatory)][string]$Scope,
    [Parameter(Mandatory)][string]$Message,
    [string]$Step
)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'Repository.Common.psm1') -Force -DisableNameChecking
$context = Get-RepositoryContext
$number = Get-BranchIssueNumber $context.Branch
$issue = Get-StageIssue $context $number
if ($issue.state -ne 'OPEN') { throw "Issue #$number is not open." }
if (-not $Step) { $Step = $issue.Roadmap }
Assert-StageStep $issue.Roadmap $Step
$title = New-CommitTitle $Type $Scope $Message
$footer = New-StageFooter $number $Step
$staged = Invoke-Git @('diff', '--cached', '--name-status') -Capture
if (-not $staged) { throw 'No staged changes. Use git add or Visual Studio Stage first.' }
Write-Host "$title`n`n$footer`n`nStaged changes:`n$staged"
if ($PSCmdlet.ShouldProcess($context.Branch, 'Commit only staged changes')) {
    Invoke-Git @('commit', '-m', $title, '-m', $footer)
}
