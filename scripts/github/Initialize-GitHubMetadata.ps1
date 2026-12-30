[CmdletBinding(SupportsShouldProcess = $true)]
param()

$ErrorActionPreference = 'Stop'

if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
    throw 'GitHub CLI (gh) is not installed. Install it and run gh auth login.'
}

& gh auth status
if ($LASTEXITCODE -ne 0) {
    throw 'GitHub CLI is not authenticated. Run gh auth login first.'
}

$repository = (& gh repo view --json nameWithOwner --jq '.nameWithOwner' | Out-String).Trim()
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($repository)) {
    throw 'Could not detect the GitHub repository. Run this script from its local clone.'
}

Write-Host "Configuring GitHub metadata for $repository" -ForegroundColor Cyan

$labels = @(
    @{ Name = 'type: feature'; Color = '1D76DB'; Description = 'New functionality' },
    @{ Name = 'type: bug'; Color = 'D73A4A'; Description = 'Incorrect or unexpected behavior' },
    @{ Name = 'type: research'; Color = '5319E7'; Description = 'Investigation or technical decision' },
    @{ Name = 'type: docs'; Color = '0075CA'; Description = 'Documentation changes' },
    @{ Name = 'type: test'; Color = '0E8A16'; Description = 'Testing and evaluation' },
    @{ Name = 'type: chore'; Color = 'BFDADC'; Description = 'Maintenance and tooling' },
    @{ Name = 'priority: P0'; Color = 'B60205'; Description = 'Blocker or immediate priority' },
    @{ Name = 'priority: P1'; Color = 'D93F0B'; Description = 'High priority' },
    @{ Name = 'priority: P2'; Color = 'FBCA04'; Description = 'Normal planned priority' },
    @{ Name = 'area: api'; Color = 'C2E0C6'; Description = 'API and application contracts' },
    @{ Name = 'area: llm'; Color = 'BFDADC'; Description = 'LLM and model integration' },
    @{ Name = 'area: agents'; Color = 'D4C5F9'; Description = 'Agents and orchestration' },
    @{ Name = 'area: workflows'; Color = 'F9D0C4'; Description = 'Workflow execution and HITL' },
    @{ Name = 'area: rag'; Color = 'C5DEF5'; Description = 'Retrieval-augmented generation' },
    @{ Name = 'area: knowledge'; Color = 'D4C5F9'; Description = 'Knowledge graphs and KAG' },
    @{ Name = 'area: infrastructure'; Color = 'EDEDED'; Description = 'Infrastructure and engineering quality' },
    @{ Name = 'area: docs'; Color = 'FEF2C0'; Description = 'Documentation and portfolio' }
)

foreach ($label in $labels) {
    $arguments = @(
        'label', 'create', $label.Name,
        '--color', $label.Color,
        '--description', $label.Description,
        '--force'
    )

    if ($PSCmdlet.ShouldProcess("$repository label '$($label.Name)'", 'Create or update')) {
        & gh @arguments
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to create/update label '$($label.Name)'."
        }
    }
}

$milestones = @(
    @{ Title = 'v0.1.0 - LLM Foundations'; Description = 'Roadmap stages 00-02: supported project baseline, Chat API, and structured output.' },
    @{ Title = 'v0.2.0 - Tools and Agents'; Description = 'Roadmap stages 03-04: safe tools and the first Agent Framework agent.' },
    @{ Title = 'v0.3.0 - Workflows and HITL'; Description = 'Roadmap stages 05-06: workflows with human approval.' },
    @{ Title = 'v0.4.0 - Knowledge Systems'; Description = 'Roadmap stages 07-08: evaluated RAG and graph-based retrieval.' },
    @{ Title = 'v0.5.0 - Engineering Quality'; Description = 'Roadmap stage 09: observability, evaluation, security, and resource governance.' },
    @{ Title = 'v1.0.0 - Portfolio Release'; Description = 'Roadmap stage 10: reproducible capstone and portfolio documentation.' },
    @{ Title = 'ML - Optional Track'; Description = 'Optional ML engineering experiments, separate from the core AI application roadmap.' }
)

$existingJson = (& gh api "repos/$repository/milestones?state=all&per_page=100" | Out-String)
if ($LASTEXITCODE -ne 0) {
    throw 'Could not retrieve existing milestones.'
}
$existingMilestones = @($existingJson | ConvertFrom-Json)

foreach ($milestone in $milestones) {
    $exists = $existingMilestones | Where-Object { $_.title -eq $milestone.Title }
    if ($exists) {
        Write-Host "Milestone already exists: $($milestone.Title)" -ForegroundColor DarkGray
        continue
    }

    if ($PSCmdlet.ShouldProcess("$repository milestone '$($milestone.Title)'", 'Create')) {
        & gh api --method POST "repos/$repository/milestones" `
            -f "title=$($milestone.Title)" `
            -f "description=$($milestone.Description)" | Out-Null

        if ($LASTEXITCODE -ne 0) {
            throw "Failed to create milestone '$($milestone.Title)'."
        }
        Write-Host "Created milestone: $($milestone.Title)" -ForegroundColor Green
    }
}

Write-Host 'GitHub labels and milestones are ready.' -ForegroundColor Green
Write-Host 'Create Issues from the repository Issue templates when each roadmap task becomes active.'
