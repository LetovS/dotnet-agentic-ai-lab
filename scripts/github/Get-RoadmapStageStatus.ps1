#requires -Version 7.4
[CmdletBinding()]
param([ValidateRange(1,2147483647)][int]$IssueNumber)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'Repository.Common.psm1') -Force -DisableNameChecking
$context = Get-RepositoryContext
if (-not $IssueNumber) { $IssueNumber = Get-BranchIssueNumber $context.Branch }
$issue = Get-StageIssue $context $IssueNumber
$pr = Find-StagePr $context $IssueNumber
[pscustomobject]@{
    Repository = $context.Repository
    CurrentBranch = $context.Branch
    Roadmap = $issue.Roadmap
    IssueNumber = $issue.number
    IssueState = $issue.state
    IssueUrl = $issue.url
    PrNumber = if ($pr) { $pr.number } else { $null }
    PrState = if ($pr) { $pr.state } else { 'NOT CREATED' }
    IsDraft = if ($pr) { $pr.isDraft } else { $null }
    PrUrl = if ($pr) { $pr.url } else { $null }
    MergeCommit = if ($pr -and $pr.mergeCommit) { $pr.mergeCommit.oid } else { $null }
}
