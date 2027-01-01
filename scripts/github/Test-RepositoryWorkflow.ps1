#requires -Version 7.4
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$passed = 0

function Assert-Equal {
    param($Expected, $Actual, [string]$Name)
    if ($Expected -cne $Actual) { throw "$Name failed. Expected '$Expected', actual '$Actual'." }
    Write-Host "PASS $Name" -ForegroundColor Green
    $script:passed++
}

function Assert-Throws {
    param([scriptblock]$Action, [string]$Name)
    $threw = $false
    try { & $Action | Out-Null }
    catch { $threw = $true }
    Assert-Equal $true $threw $Name
}

# Parse the full source with the real PowerShell parser, not a brace counter.
$files = @('Repository.Common.psm1', 'Start-RoadmapStage.ps1', 'New-StageCommit.ps1', 'Publish-RoadmapStage.ps1', 'Complete-RoadmapStage.ps1', 'Get-RoadmapStageStatus.ps1', 'Test-RepositoryWorkflow.ps1')
foreach ($file in $files) {
    $tokens = $null
    $errors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $file), [ref]$tokens, [ref]$errors)
    if ($errors.Count -ne 0) { throw "Parse failure in ${file}: $($errors -join '; ')" }
    Assert-Equal 0 $errors.Count "Parse $file"
}
Import-Module (Join-Path $PSScriptRoot 'Repository.Common.psm1') -Force -DisableNameChecking

Assert-Equal 'LetovS/dotnet-agentic-ai-lab' (ConvertTo-GitHubRepository 'https://github.com/LetovS/dotnet-agentic-ai-lab.git') 'HTTPS origin'
Assert-Equal 'LetovS/dotnet-agentic-ai-lab' (ConvertTo-GitHubRepository 'git@github.com:LetovS/dotnet-agentic-ai-lab.git') 'SSH origin'
Assert-Equal 'LetovS/dotnet-agentic-ai-lab' (ConvertTo-GitHubRepository 'ssh://git@github.com/LetovS/dotnet-agentic-ai-lab') 'SSH URI origin'
Assert-Throws { ConvertTo-GitHubRepository 'https://gitlab.example.com/team/repo.git' } 'Reject non-GitHub origin'
Assert-Equal 11 (Get-BranchIssueNumber 'chore/11-repository-workflow') 'Issue number from chore branch'
Assert-Equal 13 (Get-BranchIssueNumber 'feat/13-reliability') 'Issue number from feature branch'
Assert-Throws { Get-BranchIssueNumber 'develop' } 'Reject develop as work branch'
Assert-Throws { Get-BranchIssueNumber 'feat/0-invalid' } 'Reject zero issue number'
Assert-Equal 'feat/13-reliability' (New-WorkBranchName 'feature' 13 'reliability') 'Feature branch name'
Assert-Equal 'fix/14-bug' (New-WorkBranchName 'bug' 14 'bug') 'Bug branch name'
Assert-Equal 'chore/11-repository-workflow' (New-WorkBranchName 'chore' 11 'repository-workflow') 'Chore branch name'
Assert-Equal '01.6' (Get-StageIdFromTitle '[01.6] Implement LLM reliability') 'Roadmap ID'
Assert-Equal 'DEV-01' (Get-StageIdFromTitle '[DEV-01] Automate repository workflow') 'Technical iteration ID'
Assert-Throws { Get-StageIdFromTitle 'Missing roadmap prefix' } 'Reject unstructured issue title'
Assert-StageStep '01.6' '01.6.1'
Assert-Equal 'Refs #13' ((New-StageFooter 13 '01.6.1') -split "`n")[0] 'Generated issue footer'
Assert-Equal "Refs #11`nRoadmap: DEV-01" (New-StageFooter 11 'DEV-01') 'Technical iteration footer'
Assert-Throws { Assert-StageStep '01.6' '01.60.1' } 'Reject unrelated stage'
Assert-Throws { Assert-StageStep 'DEV-01' '01.6' } 'Reject unrelated technical iteration'
Assert-Equal 'chore(repo): automate repository workflow' (New-CommitTitle 'chore' 'repo' 'automate repository workflow') 'Conventional Commit title'
Assert-Throws { New-CommitTitle 'feat' 'ai' 'unsupported scope' } 'Reject invalid scope ai'
Assert-Throws { New-CommitTitle 'docs' 'research' 'unsupported scope' } 'Reject invalid scope research'
Assert-Throws { New-CommitTitle 'chore' 'repo' 'trailing period.' } 'Reject trailing period'
Assert-Throws { New-CommitTitle 'chore' 'repo' "first`nsecond" } 'Reject multiline subject'
Assert-Throws { Assert-CommitTitle 'update files' } 'Reject invalid PR title'
$context = [pscustomobject]@{ Base = 'develop' }
$issue = [pscustomobject]@{ number = 11; Roadmap = 'DEV-01' }
$pr = [pscustomobject]@{ isCrossRepository = $false; baseRefName = 'develop'; headRefName = 'chore/11-repository-workflow'; title = 'chore(repo): automate repository workflow'; body = "Summary`n`nRefs #11`nRoadmap: DEV-01"; number = 12 }
Assert-PrContract $context $issue $pr
Assert-Equal $true $true 'Valid PR contract'
$pr.body = "Refs #<issue-number>`nRoadmap: DEV-01"
Assert-Throws { Assert-PrContract $context $issue $pr } 'Reject placeholder footer'
$pr.body = "Refs #11`nRoadmap: DEV-01"
$pr.baseRefName = 'main'
Assert-Throws { Assert-PrContract $context $issue $pr } 'Reject wrong target branch'
$pr.baseRefName = 'develop'
$pr.isCrossRepository = $true
Assert-Throws { Assert-PrContract $context $issue $pr } 'Reject cross-repository PR'

# Ensure a native nonzero exit is treated as an error (no GitHub mutation).
$pwsh = (Get-Process -Id $PID).Path
Assert-Equal 'ok' (Invoke-CheckedNative $pwsh @('-NoProfile', '-Command', 'Write-Output ok; exit 0') -Capture) 'Native command success'
Assert-Throws { Invoke-CheckedNative $pwsh @('-NoProfile', '-Command', 'exit 17') -Capture } 'Native failure stops execution'
Write-Host "PASS: $passed local checks. No GitHub writes." -ForegroundColor Green
