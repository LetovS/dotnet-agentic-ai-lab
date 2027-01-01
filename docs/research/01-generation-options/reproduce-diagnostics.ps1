# Reproduction aid reconstructed from the manual 2027-01-01 diagnostics.
# Requires running local Ollama and AgenticAI.Api; not a deterministic CI test.
[CmdletBinding()]
param(
    [string]$OllamaUri = 'http://127.0.0.1:11434',
    [string]$ApiUri = 'https://localhost:5005',
    [string]$ReportDirectory = (Join-Path ([System.IO.Path]::GetTempPath()) ('generation-diagnostic-' + (Get-Date -Format 'yyyyMMdd-HHmmss')))
)
$ErrorActionPreference = 'Stop'
$prompt = @(
    'Suggest five original names for a .NET AI assistant'
    'for an enterprise document management system.'
    ''
    'Provide a short explanation for each name.'
    'Answer in English.'
) -join "`n"

function Get-ResponseHash([string]$Text) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        [BitConverter]::ToString($sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($Text))).Replace('-', '')
    }
    finally { $sha.Dispose() }
}

function Invoke-NativeChat([string]$Message, [double]$Temperature, [int]$Seed) {
    $body = @{
        model = 'qwen2.5:3b'
        stream = $false
        messages = @(@{ role = 'user'; content = $Message })
        options = @{
            temperature = $Temperature; top_p = 0.9; top_k = 40
            num_predict = 128; num_ctx = 4096; seed = $Seed
        }
    } | ConvertTo-Json -Depth 10
    Invoke-RestMethod -Uri "$($OllamaUri.TrimEnd('/'))/api/chat" -Method Post `
        -ContentType 'application/json' -Body $body -TimeoutSec 300
}

function Convert-NativeResult($Response) {
    $text = $Response.message.content
    if ($text -isnot [string]) { throw 'Native response text is missing.' }
    $speed = if ($Response.eval_duration -gt 0) {
        [Math]::Round($Response.eval_count / ($Response.eval_duration / 1e9), 2)
    } else { $null }
    [PSCustomObject]@{
        Hash = Get-ResponseHash $text
        InputTokens = $Response.prompt_eval_count
        OutputTokens = $Response.eval_count
        FinishReason = $Response.done_reason
        PromptEvalMs = [Math]::Round($Response.prompt_eval_duration / 1e6, 2)
        TokensPerSec = $speed
        DurationMs = [Math]::Round($Response.total_duration / 1e6, 2)
        Response = $text
    }
}

New-Item -ItemType Directory -Force -Path $ReportDirectory | Out-Null
# Establish a repeated-target prompt condition before the five measured runs.
# This explicit setup standardizes the historical diagnostic starting state.
$null = Invoke-NativeChat $prompt 0 42
$seeds = @(42, 42, 123, 123, 42)
$native = @(
    for ($i = 0; $i -lt $seeds.Count; $i++) {
        Write-Host "Native $($i + 1) / $($seeds.Count)"
        $row = Convert-NativeResult (Invoke-NativeChat $prompt 0 $seeds[$i])
        $row | Add-Member -NotePropertyName Run -NotePropertyValue ($i + 1)
        $row | Add-Member -NotePropertyName Seed -NotePropertyValue $seeds[$i]
        $row
    }
)
$referenceHash = $native[0].Hash
$application = @(
    for ($i = 0; $i -lt $seeds.Count; $i++) {
        Write-Host "Application $($i + 1) / $($seeds.Count)"
        $body = @{
            message = $prompt
            options = @{ temperature = 0; topP = 0.9; topK = 40; maxOutputTokens = 128; seed = $seeds[$i] }
        } | ConvertTo-Json -Depth 10
        $watch = [System.Diagnostics.Stopwatch]::StartNew()
        $response = Invoke-RestMethod -Uri "$($ApiUri.TrimEnd('/'))/api/chat" -Method Post `
            -ContentType 'application/json' -Body $body -TimeoutSec 300
        $watch.Stop()
        if ($response.response -isnot [string]) { throw 'Application response text is missing.' }
        $hash = Get-ResponseHash $response.response
        [PSCustomObject]@{
            Run = $i + 1; Seed = $seeds[$i]; Hash = $hash
            MatchesNative = ($hash -eq $referenceHash)
            DurationMs = [Math]::Round($watch.Elapsed.TotalMilliseconds, 2)
            ResponseChars = $response.response.Length
            Response = $response.response
        }
    }
)
$cache = @(
    foreach ($cycle in 1..2) {
        Write-Host "Cycle $cycle | Warmup"
        $null = Invoke-NativeChat 'Reply with OK.' 0.8 42
        foreach ($phase in @('AfterWarmup', 'Repeated')) {
            Write-Host "Cycle $cycle | $phase"
            $row = Convert-NativeResult (Invoke-NativeChat $prompt 0 42)
            $row | Add-Member -NotePropertyName Cycle -NotePropertyValue $cycle
            $row | Add-Member -NotePropertyName Phase -NotePropertyValue $phase
            $row | Add-Member -NotePropertyName MatchesNative -NotePropertyValue ($row.Hash -eq $referenceHash)
            $row
        }
    }
)
$native | Format-Table Run, Seed, InputTokens, OutputTokens, FinishReason, TokensPerSec, DurationMs
$application | Format-Table Run, Seed, MatchesNative, DurationMs, ResponseChars
$cache | Format-Table Cycle, Phase, MatchesNative, InputTokens, OutputTokens, PromptEvalMs, DurationMs
$native | ConvertTo-Json -Depth 10 | Set-Content -Encoding UTF8 (Join-Path $ReportDirectory 'native-greedy.json')
$application | ConvertTo-Json -Depth 10 | Set-Content -Encoding UTF8 (Join-Path $ReportDirectory 'application-greedy.json')
$cache | ConvertTo-Json -Depth 10 | Set-Content -Encoding UTF8 (Join-Path $ReportDirectory 'prompt-cache.json')
Write-Host "Reports: $ReportDirectory"
