#requires -Version 7.4
<#
.SYNOPSIS
    Compare buffered and SSE chat responses using a single HTTP client.
.DESCRIPTION
    Each measured request is preceded by a full warmup with the identical
    request body and endpoint. Pairs alternate mode order. This measures
    client-observed latency, not model token generation throughput.
#>
[CmdletBinding()]
param(
    [string]$BaseUrl = 'https://localhost:5005',
    [ValidateSet('chat', 'conversation')]
    [string]$Scenario = 'chat',
    [ValidateRange(1, 20)]
    [int]$Pairs = 4,
    [ValidateRange(1, 1024)]
    [int]$MaxOutputTokens = 256,
    [ValidateRange(1, 1800)]
    [int]$TimeoutSeconds = 300,
    [string]$Model = 'qwen2.5:3b',
    [int]$ContextLength = 4096,
    [string]$GitCommit = 'unknown',
    [string]$ReportPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$BaseUrl = $BaseUrl.TrimEnd('/')

if ([string]::IsNullOrWhiteSpace($ReportPath)) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $ReportPath = Join-Path ([System.IO.Path]::GetTempPath()) "streaming-$Scenario-$stamp.json"
}
$ReportPath = [System.IO.Path]::GetFullPath($ReportPath)
$null = [System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($ReportPath))
if (Test-Path -LiteralPath $ReportPath) {
    throw "Report already exists: $ReportPath"
}

$prompt = @'
Explain how Retrieval-Augmented Generation works in an enterprise document management system.
Cover document indexing, retrieval, generation and one limitation.
Answer in four concise numbered points, in English. No introduction or conclusion.
'@

$options = [ordered]@{
    temperature = 0
    topP = 0.9
    topK = 40
    maxOutputTokens = $MaxOutputTokens
    seed = 42
}

if ($Scenario -eq 'chat') {
    $payload = [ordered]@{ message = $prompt; options = $options }
    $endpoint = '/api/chat'
}
else {
    $payload = [ordered]@{
        messages = @(
            @{ role = 'system'; content = 'Answer in English.' }
            @{ role = 'user'; content = 'What does RAG stand for?' }
            @{ role = 'assistant'; content = 'Retrieval-Augmented Generation.' }
            @{ role = 'user'; content = $prompt }
        )
        options = $options
    }
    $endpoint = '/api/chat/conversation'
}
$json = $payload | ConvertTo-Json -Depth 10 -Compress

function Get-Sha256([string]$Text) {
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($Text)
    return [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData($bytes))
}

function Invoke-ChatMeasurement {
    param(
        [System.Net.Http.HttpClient]$Client,
        [string]$Uri,
        [string]$Json,
        [ValidateSet('buffered', 'streaming')][string]$Mode,
        [ValidateSet('warmup', 'measurement')][string]$Phase,
        [int]$Pair,
        [int]$TimeoutSeconds
    )

    $request = [System.Net.Http.HttpRequestMessage]::new(
        [System.Net.Http.HttpMethod]::Post, [uri]$Uri)
    $request.Content = [System.Net.Http.StringContent]::new(
        $Json, [System.Text.Encoding]::UTF8, 'application/json')
    $request.Headers.Accept.ParseAdd($(if ($Mode -eq 'streaming') { 'text/event-stream' } else { 'application/json' }))
    $cts = [System.Threading.CancellationTokenSource]::new()
    $cts.CancelAfter([TimeSpan]::FromSeconds($TimeoutSeconds))
    $token = $cts.Token
    $response = $null
    $reader = $null
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $result = [ordered]@{
        pair = $Pair
        phase = $Phase
        mode = $Mode
        endpoint = $Uri
        startedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        success = $false
        statusCode = $null
        httpVersion = $null
        headersMs = $null
        firstChunkMs = $null
        firstTextMs = $null
        lastChunkMs = $null
        completedMs = $null
        totalMs = $null
        chunkCount = $null
        responseChars = $null
        responseSha256 = $null
        response = $null
        chunks = @()
        error = $null
    }
    $chunks = [System.Collections.Generic.List[object]]::new()
    $text = [System.Text.StringBuilder]::new()

    try {
        $response = $Client.SendAsync(
            $request, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead,
            $token).GetAwaiter().GetResult()
        $result.headersMs = [Math]::Round($watch.Elapsed.TotalMilliseconds, 3)
        $result.statusCode = [int]$response.StatusCode
        $result.httpVersion = $response.Version.ToString()

        if (-not $response.IsSuccessStatusCode) {
            $errorBody = $response.Content.ReadAsStringAsync($token).GetAwaiter().GetResult()
            throw "HTTP $($result.statusCode): $errorBody"
        }

        if ($Mode -eq 'buffered') {
            if ($response.Content.Headers.ContentType.MediaType -ne 'application/json') {
                throw 'Expected application/json.'
            }
            $body = $response.Content.ReadAsStringAsync($token).GetAwaiter().GetResult()
            $data = ConvertFrom-Json -InputObject $body -AsHashtable
            if ($data -isnot [System.Collections.IDictionary] -or $data['response'] -isnot [string]) {
                throw 'Expected a JSON response string.'
            }
            $null = $text.Append([string]$data['response'])
        }
        else {
            if ($response.Content.Headers.ContentType.MediaType -ne 'text/event-stream') {
                throw 'Expected text/event-stream.'
            }
            $responseStream = $response.Content.ReadAsStreamAsync($token).GetAwaiter().GetResult()
            $reader = [System.IO.StreamReader]::new(
                $responseStream, [System.Text.Encoding]::UTF8, $true, 4096, $true)
            $completed = $false
            $previousMs = $null

            # Strict reader for our API's event/data/blank-line contract.
            # This is not a general-purpose SSE parser.
            while ($true) {
                $eventLine = $reader.ReadLineAsync($token).AsTask().GetAwaiter().GetResult()
                if ($null -eq $eventLine) { break }
                if ($completed) { throw 'Unexpected event after completed.' }
                if (-not $eventLine.StartsWith('event: ')) { throw "Invalid event line: $eventLine" }

                $dataLine = $reader.ReadLineAsync($token).AsTask().GetAwaiter().GetResult()
                $separator = $reader.ReadLineAsync($token).AsTask().GetAwaiter().GetResult()
                if ($null -eq $dataLine -or -not $dataLine.StartsWith('data: ') -or $separator -cne '') {
                    throw 'Invalid or incomplete SSE frame.'
                }
                $eventName = $eventLine.Substring(7)
                $data = ConvertFrom-Json -InputObject ($dataLine.Substring(6)) -AsHashtable
                $nowMs = [Math]::Round($watch.Elapsed.TotalMilliseconds, 3)

                switch -CaseSensitive ($eventName) {
                    'delta' {
                        if ($data['text'] -isnot [string] -or $data['text'].Length -eq 0) {
                            throw 'Expected a non-empty delta string.'
                        }
                        if ($null -eq $result.firstChunkMs) {
                            $result.firstChunkMs = $nowMs
                            $result.firstTextMs = $nowMs
                        }
                        $gap = if ($null -eq $previousMs) { $null } else {
                            [Math]::Round($nowMs - $previousMs, 3)
                        }
                        $chunks.Add([ordered]@{
                            index = $chunks.Count + 1
                            elapsedMs = $nowMs
                            gapMs = $gap
                            text = [string]$data['text']
                        })
                        $previousMs = $nowMs
                        $result.lastChunkMs = $nowMs
                        $null = $text.Append([string]$data['text'])
                    }
                    'completed' {
                        if ($data -isnot [System.Collections.IDictionary] -or $data.Count -ne 0) {
                            throw 'Expected completed with an empty JSON object.'
                        }
                        $completed = $true
                        $result.completedMs = $nowMs
                    }
                    'error' {
                        throw "SSE error: $($dataLine.Substring(6))"
                    }
                    default { throw "Unexpected SSE event: $eventName" }
                }
            }
            if (-not $completed) { throw 'Stream ended without completed.' }
            if ($chunks.Count -eq 0) { throw 'No text chunks received for the experiment.' }
        }

        if ($text.Length -eq 0) { throw 'No text received for the experiment.' }
        $watch.Stop()
        $result.totalMs = [Math]::Round($watch.Elapsed.TotalMilliseconds, 3)
        if ($Mode -eq 'buffered') { $result.firstTextMs = $result.totalMs }
        $result.success = $true
    }
    catch {
        $result.error = $_.Exception.Message
    }
    finally {
        $watch.Stop()
        if ($null -eq $result.totalMs) {
            $result.totalMs = [Math]::Round($watch.Elapsed.TotalMilliseconds, 3)
        }
        $result.response = $text.ToString()
        $result.responseChars = $result.response.Length
        $result.responseSha256 = Get-Sha256 $result.response
        if ($Mode -eq 'streaming') {
            $result.chunkCount = $chunks.Count
            $result.chunks = $chunks.ToArray()
        }
        if ($null -ne $reader) { $reader.Dispose() }
        if ($null -ne $response) { $response.Dispose() }
        $request.Dispose()
        $cts.Dispose()
    }

    return [pscustomobject]$result
}

$runs = [System.Collections.Generic.List[object]]::new()
$comparisons = [System.Collections.Generic.List[object]]::new()
$report = [ordered]@{
    schemaVersion = 1
    experiment = 'streaming-vs-buffered'
    startedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
    finishedAtUtc = $null
    baseUrl = $BaseUrl
    scenario = $Scenario
    modelLabel = $Model
    contextLengthLabel = $ContextLength
    gitCommit = $GitCommit
    scriptSha256 = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
    powerShellVersion = $PSVersionTable.PSVersion.ToString()
    dotNetRuntime = [System.Runtime.InteropServices.RuntimeInformation]::FrameworkDescription
    pairs = $Pairs
    warmupPolicy = 'Identical endpoint, prompt and options before every measured request; warmups excluded from summary.'
    payload = $payload
    runs = @()
    comparisons = @()
    error = $null
}

function Save-Report {
    $report.runs = $runs.ToArray()
    $report.comparisons = $comparisons.ToArray()
    $report | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $ReportPath -Encoding utf8
}

$client = [System.Net.Http.HttpClient]::new()
$client.Timeout = [System.Threading.Timeout]::InfiniteTimeSpan
try {
    for ($pair = 1; $pair -le $Pairs; $pair++) {
        $modes = if ($pair % 2 -eq 1) { @('buffered', 'streaming') } else { @('streaming', 'buffered') }
        $measured = @{}
        foreach ($mode in $modes) {
            $uri = "$BaseUrl$endpoint"
            if ($mode -eq 'streaming') { $uri += '/stream' }
            foreach ($phase in @('warmup', 'measurement')) {
                $run = Invoke-ChatMeasurement -Client $client -Uri $uri -Json $json -Mode $mode -Phase $phase -Pair $pair -TimeoutSeconds $TimeoutSeconds
                $runs.Add($run)
                Save-Report
                if (-not $run.success) {
                    throw "Pair $pair / $mode / ${phase}: $($run.error)"
                }
                Write-Host ('Pair {0} | {1,-11} | {2,-9} | first text: {3:N1} ms | total: {4:N1} ms | chunks: {5}' -f $pair, $phase, $mode, $run.firstTextMs, $run.totalMs, $run.chunkCount)
                if ($phase -eq 'measurement') { $measured[$mode] = $run }
            }
        }
        $buffered = $measured['buffered']
        $streamed = $measured['streaming']
        $comparisons.Add([pscustomobject]@{
            pair = $pair
            order = ($modes -join ', ')
            bufferedTotalMs = $buffered.totalMs
            streamingFirstChunkMs = $streamed.firstChunkMs
            streamingTotalMs = $streamed.totalMs
            firstTextGainMs = [Math]::Round($buffered.firstTextMs - $streamed.firstTextMs, 3)
            streamingMinusBufferedMs = [Math]::Round($streamed.totalMs - $buffered.totalMs, 3)
            bufferedChars = $buffered.responseChars
            streamingChars = $streamed.responseChars
            streamingChunks = $streamed.chunkCount
            sameText = ($buffered.responseSha256 -ceq $streamed.responseSha256)
        })
        Save-Report
    }
}
catch {
    $report.error = $_.Exception.Message
    throw
}
finally {
    $client.Dispose()
    $report.finishedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
    Save-Report
    Write-Host "Report: $ReportPath"
}

$comparisons | Format-Table pair, order, bufferedTotalMs, streamingFirstChunkMs, streamingTotalMs, streamingChunks, sameText -AutoSize
