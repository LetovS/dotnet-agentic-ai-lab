#requires -Version 7.4

[CmdletBinding()]
param(
    [string]$BaseUrl = 'http://127.0.0.1:5006',

    [ValidateRange(1, 5000)]
    [int]$BufferedCancelAfterMilliseconds = 1000,

    [ValidateRange(1, 5000)]
    [int]$StreamingCancelAfterMilliseconds = 250,

    [string]$ReportPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$BaseUrl = $BaseUrl.TrimEnd('/')

if ([string]::IsNullOrWhiteSpace($ReportPath)) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'

    $ReportPath = Join-Path $env:TEMP `
        "reliability-cancellation-$stamp.json"
}

$ReportPath = [System.IO.Path]::GetFullPath($ReportPath)

if (Test-Path -LiteralPath $ReportPath) {
    throw "Report already exists: $ReportPath"
}

$null = [System.IO.Directory]::CreateDirectory(
    [System.IO.Path]::GetDirectoryName($ReportPath))

# ------------------------------------------------------------
# Experiment configuration
# ------------------------------------------------------------

$endpoints = @(
    '/api/chat'
    '/api/chat/conversation'
    '/api/chat/stream'
    '/api/chat/conversation/stream'
)

$prompt = 'Reply with a short greeting in English.'

$options = [ordered]@{
    temperature     = 0
    topP            = 0.9
    maxOutputTokens = 32
    seed            = 42
}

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

# ------------------------------------------------------------
# Cancellation exception detection
# ------------------------------------------------------------

function Test-CancellationException {
    param(
        [Parameter(Mandatory)]
        [System.Exception]$Exception
    )

    $current = $Exception

    while ($null -ne $current) {

        if ($current -is [System.OperationCanceledException]) {
            return $true
        }

        $current = $current.InnerException
    }

    return $false
}

# ------------------------------------------------------------
# HTTP transport
# ------------------------------------------------------------

$handler = [System.Net.Http.SocketsHttpHandler]::new()

# Do not drain an unfinished response after client cancellation.
$handler.MaxResponseDrainSize = 0

$client = [System.Net.Http.HttpClient]::new($handler)

$client.Timeout = [System.Threading.Timeout]::InfiniteTimeSpan

$results = [System.Collections.Generic.List[object]]::new()

try {
    foreach ($endpoint in $endpoints) {

        $streaming = $endpoint.EndsWith('/stream')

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
        }
        else {
            $payload = @{
                message = $prompt
                options = $options
            }
        }

        $json = $payload |
            ConvertTo-Json -Depth 10 -Compress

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
        }
        else {
            'application/json'
        }

        $request.Headers.Accept.ParseAdd($accept)

        # Explicit client cancellation.
        $callerCts =
            [System.Threading.CancellationTokenSource]::new()

        # Independent experiment safety guard.
        $guardCts =
            [System.Threading.CancellationTokenSource]::new(
                [TimeSpan]::FromSeconds(15))

        $linkedCts =
            [System.Threading.CancellationTokenSource]::
                CreateLinkedTokenSource(
                    $callerCts.Token,
                    $guardCts.Token)

        $response = $null
        $reader = $null

        $result = [ordered]@{
            endpoint               = $endpoint
            startedAtUtc           = [DateTimeOffset]::UtcNow.ToString('o')
            streaming              = $streaming
            statusCode             = $null
            contentType            = $null
            headersMs              = $null
            firstDeltaMs           = $null
            firstDelta             = $null
            cancellationPhase      = $null
            cancelAfterMilliseconds = $null
            callerCancelled        = $false
            guardCancelled         = $false
            cancellationObserved   = $false
            exceptionType          = $null
            totalMs                = $null
            passed                 = $false
            diagnostic             = $null
        }

        $watch = [System.Diagnostics.Stopwatch]::StartNew()

        try {

            # ------------------------------------------------
            # Buffered cancellation before response headers
            # ------------------------------------------------

            $result.cancellationPhase = 'waiting-headers'

            if (-not $streaming) {

                $result.cancelAfterMilliseconds =
                    $BufferedCancelAfterMilliseconds

                $callerCts.CancelAfter(
                    [TimeSpan]::FromMilliseconds(
                        $BufferedCancelAfterMilliseconds))
            }

            $response = $client.SendAsync(
                $request,
                [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead,
                $linkedCts.Token
            ).WaitAsync(
                $guardCts.Token
            ).GetAwaiter().GetResult()

            $result.headersMs = [Math]::Round(
                $watch.Elapsed.TotalMilliseconds,
                3)

            $result.statusCode = [int]$response.StatusCode

            if ($null -ne $response.Content.Headers.ContentType) {
                $result.contentType =
                    $response.Content.Headers.ContentType.MediaType
            }

            if (-not $streaming) {
                throw 'Buffered request completed before cancellation.'
            }

            # ------------------------------------------------
            # Streaming: receive and validate first delta
            # ------------------------------------------------

            if ($result.statusCode -ne 200) {
                throw 'Expected HTTP 200 before cancellation.'
            }

            if ($result.contentType -ne 'text/event-stream') {
                throw 'Expected SSE response.'
            }

            $result.cancellationPhase = 'reading-first-delta'

            $stream = $response.Content.ReadAsStreamAsync(
                $linkedCts.Token
            ).WaitAsync(
                $guardCts.Token
            ).GetAwaiter().GetResult()

            $reader = [System.IO.StreamReader]::new($stream)

            $eventLine = $reader.ReadLineAsync(
                $linkedCts.Token
            ).AsTask().WaitAsync(
                $guardCts.Token
            ).GetAwaiter().GetResult()

            $dataLine = $reader.ReadLineAsync(
                $linkedCts.Token
            ).AsTask().WaitAsync(
                $guardCts.Token
            ).GetAwaiter().GetResult()

            $separator = $reader.ReadLineAsync(
                $linkedCts.Token
            ).AsTask().WaitAsync(
                $guardCts.Token
            ).GetAwaiter().GetResult()

            if ($eventLine -cne 'event: delta') {
                throw 'Expected first delta event.'
            }

            if ($null -eq $dataLine -or
                -not $dataLine.StartsWith('data: ')) {

                throw 'Invalid SSE data line.'
            }

            if ($separator -cne '') {
                throw 'Invalid SSE frame separator.'
            }

            $data = $dataLine.Substring(6) |
                ConvertFrom-Json -AsHashtable

            $result.firstDelta = $data['text']

            if ($result.firstDelta -cne 'Partial response') {
                throw 'Unexpected first delta.'
            }

            $result.firstDeltaMs = [Math]::Round(
                $watch.Elapsed.TotalMilliseconds,
                3)

            Write-Host "$endpoint -> received first delta"

            # ------------------------------------------------
            # Streaming cancellation after first delta
            # ------------------------------------------------

            $result.cancellationPhase = 'waiting-next-event'

            $result.cancelAfterMilliseconds =
                $StreamingCancelAfterMilliseconds

            $callerCts.CancelAfter(
                [TimeSpan]::FromMilliseconds(
                    $StreamingCancelAfterMilliseconds))

            $null = $reader.ReadLineAsync(
                $linkedCts.Token
            ).AsTask().WaitAsync(
                $guardCts.Token
            ).GetAwaiter().GetResult()

            throw 'Unexpected SSE data or EOF before cancellation.'
        }
        catch {

            $exception = $_.Exception

            $isCancellation = Test-CancellationException `
                -Exception $exception

            $expectedPhase = if ($streaming) {
                'waiting-next-event'
            }
            else {
                'waiting-headers'
            }

            $result.exceptionType =
                $exception.GetBaseException().GetType().Name

            if ($isCancellation -and
                $callerCts.IsCancellationRequested -and
                -not $guardCts.IsCancellationRequested -and
                $result.cancellationPhase -eq $expectedPhase) {

                $result.cancellationObserved = $true
                $result.passed = $true

                Write-Host "$endpoint -> caller cancellation observed"
            }
            else {
                $result.diagnostic = $exception.ToString()
            }
        }
        finally {

            $watch.Stop()

            $result.totalMs = [Math]::Round(
                $watch.Elapsed.TotalMilliseconds,
                3)

            $result.callerCancelled =
                $callerCts.IsCancellationRequested

            $result.guardCancelled =
                $guardCts.IsCancellationRequested

            if ($null -ne $reader) {
                $reader.Dispose()
            }

            if ($null -ne $response) {
                $response.Dispose()
            }

            $request.Dispose()
            $linkedCts.Dispose()
            $callerCts.Dispose()
            $guardCts.Dispose()
        }

        $results.Add([pscustomobject]$result)
    }
}
finally {
    $client.Dispose()
}

# ------------------------------------------------------------
# Experiment report
# ------------------------------------------------------------

$report = [ordered]@{
    scenario                        = 'client-cancellation'
    providerKind                    = 'controlled-http-fake'
    providerEndpoint                = 'http://127.0.0.1:11435'
    baseUrl                         = $BaseUrl
    model                           = 'qwen2.5:3b'
    requestTimeoutSeconds           = 180
    providerStallSeconds            = 10
    bufferedCancelAfterMilliseconds = $BufferedCancelAfterMilliseconds
    streamingCancelAfterMilliseconds = $StreamingCancelAfterMilliseconds
    prompt                          = $prompt
    generationOptions               = $options
    gitCommit                       = $gitCommit
    gitWorkingTreeDirty             = $gitStatus.Count -gt 0
    gitStatus                       = $gitStatus
    scriptSha256                    = (
        Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256
    ).Hash
    powerShellVersion               = $PSVersionTable.PSVersion.ToString()
    recordedAtUtc                   = [DateTimeOffset]::UtcNow.ToString('o')
    results                         = $results.ToArray()
}

$report |
    ConvertTo-Json -Depth 20 |
    Set-Content -LiteralPath $ReportPath -Encoding utf8

$results |
    Select-Object `
        endpoint,
        statusCode,
        callerCancelled,
        cancellationObserved,
        totalMs,
        passed |
    Format-Table -AutoSize

Write-Host "Report: $ReportPath"

$failed = @(
    $results | Where-Object { -not $_.passed }
)

if ($failed.Count -gt 0) {
    throw "$($failed.Count) cancellation measurements failed."
}
