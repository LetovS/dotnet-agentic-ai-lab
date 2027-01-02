#requires -Version 7.4

[CmdletBinding()]
param(
    [string]$BaseUrl = 'http://127.0.0.1:5006',

    [Parameter(Mandatory)]
    [ValidateSet(
        'baseline',
        'provider-unavailable',
        'model-unavailable',
        'recovery',
        'timeout-before-first-delta',
        'timeout-after-first-delta',
        'invalid-response-before-delta',
        'invalid-response-after-delta',
        'retry-recovery',
        'retry-exhaustion')]
    [string]$Scenario,

    [string]$Model = 'qwen2.5:3b',

    [ValidateSet('real-ollama', 'controlled-http-fake')]
    [string]$ProviderKind = 'real-ollama',

    [string]$ProviderEndpoint = 'http://127.0.0.1:11434',

    [ValidateRange(1, 900)]
    [int]$RequestTimeoutSeconds = 180,

    [ValidateRange(0, 2)]
    [int]$MaxRetries = 1,

    [ValidateRange(1, 5000)]
    [int]$RetryDelayMilliseconds = 250,

    [string]$ReportPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# ------------------------------------------------------------
# Experiment configuration
# ------------------------------------------------------------

$controlledScenarios = @(
    'timeout-after-first-delta'
    'invalid-response-before-delta'
    'invalid-response-after-delta'
    'retry-recovery'
    'retry-exhaustion'
)

$isControlled = $Scenario -in $controlledScenarios

if (-not $PSBoundParameters.ContainsKey('ProviderKind')) {
    if ($isControlled) {
        $ProviderKind = 'controlled-http-fake'
    }
}

if (-not $PSBoundParameters.ContainsKey('ProviderEndpoint')) {
    if ($isControlled) {
        $ProviderEndpoint = 'http://127.0.0.1:11435'
    }
}

if (-not $PSBoundParameters.ContainsKey('RequestTimeoutSeconds')) {
    $RequestTimeoutSeconds = switch ($Scenario) {
        'timeout-before-first-delta' { 1 }
        'timeout-after-first-delta'  { 3 }
        default                     { 180 }
    }
}

if ($isControlled -and
    $ProviderKind -ne 'controlled-http-fake') {

    throw 'This scenario requires a controlled HTTP fake.'
}

if (-not $isControlled -and
    $ProviderKind -ne 'real-ollama') {

    throw 'This scenario requires real Ollama.'
}

if ($Scenario -eq 'retry-recovery' -and $MaxRetries -eq 0) {
    throw 'Retry recovery requires at least one retry.'
}

$BaseUrl = $BaseUrl.TrimEnd('/')
$ProviderEndpoint = $ProviderEndpoint.TrimEnd('/')

if ([string]::IsNullOrWhiteSpace($ReportPath)) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'

    $ReportPath = Join-Path $env:TEMP `
        "reliability-$Scenario-$stamp.json"
}

$ReportPath = [System.IO.Path]::GetFullPath($ReportPath)

if (Test-Path -LiteralPath $ReportPath) {
    throw "Report already exists: $ReportPath"
}

$null = [System.IO.Directory]::CreateDirectory(
    [System.IO.Path]::GetDirectoryName($ReportPath))

$endpoints = @(
    '/api/chat'
    '/api/chat/conversation'
    '/api/chat/stream'
    '/api/chat/conversation/stream'
)

if ($Scenario -in @(
    'timeout-after-first-delta'
    'invalid-response-after-delta'
)) {
    $endpoints = @(
        '/api/chat/stream'
        '/api/chat/conversation/stream'
    )
}

$prompt = 'Reply with a short greeting in English.'

$options = [ordered]@{
    temperature     = 0
    topP            = 0.9
    maxOutputTokens = 32
    seed            = 42
}

# ------------------------------------------------------------
# Git metadata
# ------------------------------------------------------------

$repositoryRoot = [System.IO.Path]::GetFullPath(
    (Join-Path $PSScriptRoot '../..'))

$gitCommit = git -C $repositoryRoot rev-parse HEAD

if ($LASTEXITCODE -ne 0) {
    throw 'Unable to determine Git commit.'
}

$gitStatus = @(git -C $repositoryRoot status --short)

if ($LASTEXITCODE -ne 0) {
    throw 'Unable to determine Git working tree status.'
}

$scriptSha256 = (
    Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256
).Hash

$faultServerSourceSha256 = $null

if ($isControlled) {
    $sourcePath = Join-Path $PSScriptRoot `
        'OllamaFaultServer/Program.cs'

    $faultServerSourceSha256 = (
        Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256
    ).Hash
}

# ------------------------------------------------------------
# Expected contract
# ------------------------------------------------------------

function Get-ExpectedContract {
    param(
        [string]$Scenario,

        [bool]$Streaming,

        [int]$MaxRetries
    )

    $contract = [ordered]@{
        status   = 200
        code     = $null
        attempts = $null
        text     = $null
    }

    switch ($Scenario) {

        'provider-unavailable' {
            $contract.status = 503
            $contract.code = 'provider_unavailable'
        }

        'model-unavailable' {
            $contract.status = 503
            $contract.code = 'model_unavailable'
        }

        'timeout-before-first-delta' {
            $contract.status = 504
            $contract.code = 'provider_timeout'
        }

        'timeout-after-first-delta' {
            $contract.code = 'provider_timeout'
            $contract.attempts = 1
            $contract.text = 'Partial response'
        }

        'invalid-response-before-delta' {
            $contract.status = 502
            $contract.code = 'invalid_provider_response'
            $contract.attempts = 1
        }

        'invalid-response-after-delta' {
            $contract.code = 'invalid_provider_response'
            $contract.attempts = 1
            $contract.text = 'Partial response'
        }

        'retry-recovery' {
            if ($Streaming) {
                $contract.status = 503
                $contract.code = 'provider_overloaded'
                $contract.attempts = 1
            } else {
                $contract.attempts = 2
                $contract.text = 'Recovery response'
            }
        }

        'retry-exhaustion' {
            $contract.status = 503
            $contract.code = 'provider_overloaded'

            $contract.attempts = if ($Streaming) {
                1
            } else {
                $MaxRetries + 1
            }
        }
    }

    return $contract
}

# ------------------------------------------------------------
# Ollama model lifecycle
# ------------------------------------------------------------

function Reset-OllamaModel {
    param(
        [string]$Model,

        [string]$Endpoint
    )

    $payload = @{
        model      = $Model
        keep_alive = 0
        stream     = $false
    } | ConvertTo-Json -Compress

    $null = Invoke-RestMethod `
        -Uri "$Endpoint/api/generate" `
        -Method Post `
        -ContentType 'application/json' `
        -Body $payload `
        -TimeoutSec 30

    $deadline = [DateTimeOffset]::UtcNow.AddSeconds(20)

    do {
        $state = Invoke-RestMethod `
            -Uri "$Endpoint/api/ps" `
            -TimeoutSec 5

        $loaded = @(
            $state.models | Where-Object {
                $null -ne $_ -and $_.name -eq $Model
            }
        )

        if ($loaded.Count -eq 0) {
            Write-Host "Model is unloaded: $Model"

            return
        }

        Start-Sleep -Milliseconds 250

    } while ([DateTimeOffset]::UtcNow -lt $deadline)

    throw "Unable to unload model: $Model"
}

# ------------------------------------------------------------
# Fault Server management
# ------------------------------------------------------------

function Reset-FaultServer {
    param(
        [string]$Endpoint,

        [string]$Mode
    )

    $payload = @{
        mode = $Mode
    } | ConvertTo-Json -Compress

    $state = Invoke-RestMethod `
        -Uri "$Endpoint/__fault/reset" `
        -Method Post `
        -ContentType 'application/json' `
        -Body $payload `
        -TimeoutSec 5

    if ($state.mode -ne $Mode -or
        $state.attempts -ne 0 -or
        [string]::IsNullOrWhiteSpace($state.runId)) {

        throw 'Fault Server reset failed.'
    }

    return $state
}

# ------------------------------------------------------------
# ProblemDetails validation
# ------------------------------------------------------------

function Assert-ProblemResponse {
    param(
        $Result,

        $Contract
    )

    if ($Result.contentType -ne 'application/problem+json') {
        throw 'Expected ProblemDetails.'
    }

    $problem = $Result.body |
        ConvertFrom-Json -AsHashtable

    $Result.errorCode = $problem['code']
    $Result.traceId = $problem['traceId']

    if ($problem['status'] -ne $Contract.status) {
        throw 'Unexpected ProblemDetails status.'
    }

    if ($Result.errorCode -ne $Contract.code) {
        throw 'Unexpected ProblemDetails error code.'
    }

    if ([string]::IsNullOrWhiteSpace($Result.traceId)) {
        throw 'Missing traceId.'
    }

    if ([string]::IsNullOrWhiteSpace($problem['title'])) {
        throw 'Missing ProblemDetails title.'
    }

    if ($problem.Contains('stackTrace')) {
        throw 'Stack trace exposed.'
    }
}

# ------------------------------------------------------------
# SSE validation
# ------------------------------------------------------------

function Assert-SseResponse {
    param(
        $Result,

        $Contract
    )

    if ($Result.contentType -ne 'text/event-stream') {
        throw 'Expected SSE response.'
    }

    $expectError = $null -ne $Contract.code

    $expectedTerminal = if ($expectError) {
        'error'
    } else {
        'completed'
    }

    $eventNames =
        [System.Collections.Generic.List[string]]::new()

    $text = [System.Text.StringBuilder]::new()

    $frames = $Result.body -split '\r?\n\r?\n'

    foreach ($frame in $frames) {

        if ($frame -eq '') {
            continue
        }

        $lines = $frame -split '\r?\n'

        if ($lines.Count -ne 2 -or
            -not $lines[0].StartsWith('event: ') -or
            -not $lines[1].StartsWith('data: ')) {

            throw 'Invalid SSE frame.'
        }

        if ($eventNames.Contains('completed') -or
            $eventNames.Contains('error')) {

            throw 'Event received after terminal event.'
        }

        $name = $lines[0].Substring(7)

        $eventNames.Add($name)

        $Result.events = $eventNames.ToArray()

        $data = $lines[1].Substring(6) |
            ConvertFrom-Json -AsHashtable

        switch ($name) {

            'delta' {
                if ($data['text'] -isnot [string]) {
                    throw 'Invalid delta text.'
                }

                $null = $text.Append($data['text'])
            }

            'completed' {
                if ($expectError) {
                    throw 'Expected error, received completed.'
                }
            }

            'error' {
                $Result.errorCode = $data['code']
                $Result.traceId = $data['traceId']

                if (-not $expectError) {
                    throw 'Unexpected SSE error.'
                }

                if ($Result.errorCode -ne $Contract.code) {
                    throw 'Unexpected SSE error code.'
                }

                if ([string]::IsNullOrWhiteSpace(
                    $Result.traceId)) {

                    throw 'Missing traceId.'
                }

                if ([string]::IsNullOrWhiteSpace(
                    $data['message'])) {

                    throw 'Missing SSE error message.'
                }

                if ($data.Contains('stackTrace')) {
                    throw 'Stack trace exposed.'
                }
            }

            default {
                throw "Unexpected SSE event: $name"
            }
        }
    }

    if ($eventNames.Count -eq 0 -or
        $eventNames[$eventNames.Count - 1] -ne
            $expectedTerminal) {

        throw "Missing terminal event: $expectedTerminal"
    }

    $responseText = $text.ToString()

    if ([string]::IsNullOrWhiteSpace($responseText)) {
        throw 'Empty streaming response.'
    }

    if ($null -ne $Contract.text -and
        $responseText -cne $Contract.text) {

        throw 'Unexpected streaming response text.'
    }

    if ($expectError) {
        if ($eventNames.Count -ne 2 -or
            $eventNames[0] -ne 'delta' -or
            $eventNames[1] -ne 'error') {

            throw 'Expected exactly delta -> error.'
        }
    }
}

# ------------------------------------------------------------
# Buffered validation
# ------------------------------------------------------------

function Assert-BufferedResponse {
    param(
        $Result,

        $Contract
    )

    if ($Result.contentType -ne 'application/json') {
        throw 'Expected JSON response.'
    }

    $data = $Result.body |
        ConvertFrom-Json -AsHashtable

    $responseText = $data['response']

    if ([string]::IsNullOrWhiteSpace($responseText)) {
        throw 'Empty buffered response.'
    }

    if ($null -ne $Contract.text -and
        $responseText -cne $Contract.text) {

        throw 'Unexpected buffered response text.'
    }
}

# ------------------------------------------------------------
# HTTP transport
# ------------------------------------------------------------

$client = [System.Net.Http.HttpClient]::new()

$client.Timeout =
    [System.Threading.Timeout]::InfiniteTimeSpan

$results = [System.Collections.Generic.List[object]]::new()

try {
    foreach ($endpoint in $endpoints) {

        $streaming = $endpoint.EndsWith('/stream')

        $contract = Get-ExpectedContract `
            -Scenario $Scenario `
            -Streaming $streaming `
            -MaxRetries $MaxRetries

        $faultRun = $null

        # ----------------------------------------------------
        # Scenario preparation
        # ----------------------------------------------------

        if ($Scenario -eq 'timeout-before-first-delta') {
            Reset-OllamaModel `
                -Model $Model `
                -Endpoint $ProviderEndpoint
        }

        if ($isControlled) {
            $faultRun = Reset-FaultServer `
                -Endpoint $ProviderEndpoint `
                -Mode $Scenario
        }

        if ($endpoint.Contains('/conversation')) {
            $payload = @{
                messages = @(
                    @{
                        role    = 'user'
                        content = $prompt
                    }
                )
                options = $options
            }
        } else {
            $payload = @{
                message = $prompt
                options = $options
            }
        }

        $json = $payload |
            ConvertTo-Json -Depth 10 -Compress

        # ----------------------------------------------------
        # HTTP request
        # ----------------------------------------------------

        $request = [System.Net.Http.HttpRequestMessage]::new(
            [System.Net.Http.HttpMethod]::Post,
            "$BaseUrl$endpoint")

        $request.Content =
            [System.Net.Http.StringContent]::new(
                $json,
                [System.Text.Encoding]::UTF8,
                'application/json')

        $accept = if ($streaming) {
            'text/event-stream'
        } else {
            'application/json'
        }

        $request.Headers.Accept.ParseAdd($accept)

        $cts = [System.Threading.CancellationTokenSource]::new()

        $clientTimeoutSeconds = [Math]::Max(
            210,
            $RequestTimeoutSeconds + 30)

        $cts.CancelAfter(
            [TimeSpan]::FromSeconds($clientTimeoutSeconds))

        $response = $null

        $result = [ordered]@{
            endpoint           = $endpoint
            startedAtUtc       = [DateTimeOffset]::UtcNow.ToString('o')
            expectedStatus     = $contract.status
            expectedCode       = $contract.code
            expectedAttempts   = $contract.attempts
            actualAttempts     = $null
            sameRequestBody    = $null
            faultRunId         = $null
            statusCode         = $null
            contentType        = $null
            errorCode          = $null
            traceId            = $null
            headersMs          = $null
            totalMs            = $null
            events             = @()
            body               = $null
            passed             = $false
            diagnostic         = $null
        }

        if ($null -ne $faultRun) {
            $result.faultRunId = $faultRun.runId
        }

        $watch = [System.Diagnostics.Stopwatch]::StartNew()

        try {

            $response = $client.SendAsync(
                $request,
                [System.Net.Http.HttpCompletionOption]::
                    ResponseHeadersRead,
                $cts.Token
            ).GetAwaiter().GetResult()

            $result.headersMs = [Math]::Round(
                $watch.Elapsed.TotalMilliseconds,
                3)

            $result.statusCode = [int]$response.StatusCode

            if ($null -ne $response.Content.Headers.ContentType) {
                $result.contentType =
                    $response.Content.Headers.ContentType.MediaType
            }

            $result.body = $response.Content.ReadAsStringAsync(
                $cts.Token
            ).GetAwaiter().GetResult()

            if ($result.body.Contains('FAULT_TEST_PRIVATE_DETAIL')) {
                throw 'Private provider error details exposed.'
            }

            if ($result.statusCode -ne $contract.status) {
                throw (
                    "Unexpected HTTP status. " +
                    "Expected: $($contract.status); " +
                    "Actual: $($result.statusCode)."
                )
            }

            if ($contract.status -ne 200) {

                Assert-ProblemResponse `
                    -Result $result `
                    -Contract $contract

            } elseif ($streaming) {

                Assert-SseResponse `
                    -Result $result `
                    -Contract $contract

            } else {

                Assert-BufferedResponse `
                    -Result $result `
                    -Contract $contract
            }

            $result.passed = $true

        } catch {

            $result.diagnostic = $_.Exception.ToString()

        } finally {

            $watch.Stop()

            $result.totalMs = [Math]::Round(
                $watch.Elapsed.TotalMilliseconds,
                3)

            if ($null -ne $response) {
                $response.Dispose()
            }

            $request.Dispose()
            $cts.Dispose()
        }

        # ----------------------------------------------------
        # Verify actual provider attempts
        # ----------------------------------------------------

        if ($isControlled) {

            try {

                $stats = Invoke-RestMethod `
                    -Uri "$ProviderEndpoint/__fault/stats" `
                    -TimeoutSec 5

                $result.actualAttempts = [int]$stats.attempts

                $result.sameRequestBody =
                    [bool]$stats.sameRequestBody

                if ($stats.runId -ne $faultRun.runId -or
                    $stats.mode -ne $Scenario) {

                    throw 'Fault Server run mismatch.'
                }

                if ($result.actualAttempts -ne
                    $result.expectedAttempts) {

                    throw (
                        "Unexpected attempt count. " +
                        "Expected: $($result.expectedAttempts); " +
                        "Actual: $($result.actualAttempts)."
                    )
                }

                if ($result.actualAttempts -gt 1 -and
                    -not $result.sameRequestBody) {

                    throw 'Retry changed the provider request body.'
                }

            } catch {

                $result.passed = $false

                $result.diagnostic = (
                    @(
                        $result.diagnostic
                        $_.Exception.ToString()
                    ) | Where-Object {
                        -not [string]::IsNullOrWhiteSpace($_)
                    }
                ) -join "`n"
            }
        }

        $results.Add([pscustomobject]$result)
    }

} finally {

    $client.Dispose()
}

# ------------------------------------------------------------
# Experiment report
# ------------------------------------------------------------

$report = [ordered]@{
    scenario                = $Scenario
    model                   = $Model
    baseUrl                 = $BaseUrl
    providerKind            = $ProviderKind
    providerEndpoint        = $ProviderEndpoint
    requestTimeoutSeconds   = $RequestTimeoutSeconds
    maxRetries              = $MaxRetries
    retryDelayMilliseconds  = $RetryDelayMilliseconds
    prompt                  = $prompt
    generationOptions       = $options
    gitCommit               = $gitCommit
    gitWorkingTreeDirty     = $gitStatus.Count -gt 0
    gitStatus               = $gitStatus
    scriptSha256            = $scriptSha256
    faultServerSourceSha256 = $faultServerSourceSha256
    powerShellVersion       = $PSVersionTable.PSVersion.ToString()
    recordedAtUtc           = [DateTimeOffset]::UtcNow.ToString('o')
    results                 = $results.ToArray()
}

$report |
    ConvertTo-Json -Depth 20 |
    Set-Content -LiteralPath $ReportPath -Encoding utf8

$results |
    Select-Object `
        endpoint,
        statusCode,
        errorCode,
        expectedAttempts,
        actualAttempts,
        totalMs,
        passed |
    Format-Table -AutoSize

Write-Host "Report: $ReportPath"

$failed = @(
    $results | Where-Object { -not $_.passed }
)

if ($failed.Count -gt 0) {
    throw "$($failed.Count) reliability measurements failed."
}
