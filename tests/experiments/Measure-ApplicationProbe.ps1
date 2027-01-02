#requires -Version 7.4
<#
.SYNOPSIS
    Capture and replay actual OllamaSharp requests for P01. Calibration only.
.DESCRIPTION
    Start a fresh OllamaBenchmarkRelay and a Release AgenticAI.Api configured
    to use it. Four sequential cold calls: application and replay, for each
    public mode. No benchmark statistics are produced.
#>
[CmdletBinding()]
param(
    [string]$ExpectedServerVersion = '0.40.26',
    [string]$OutputDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ollama = 'http://127.0.0.1:11434'
$relay = 'http://127.0.0.1:11436'
$api = 'http://127.0.0.1:5006'
$model = 'qwen2.5:3b'
$digest = '357c53fb659c5076de1d65ccb0b397446227b71a42be9d1603d46168015c9e4b'
$utf8 = [System.Text.UTF8Encoding]::new($false, $true)
$prompt = "Explain the difference between HTTP 502 and HTTP 503`nin exactly two short sentences."
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $suffix = [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $OutputDirectory = Join-Path $env:TEMP "application-probe-$stamp-$suffix"
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Output directory already exists.' }
$null = [IO.Directory]::CreateDirectory($OutputDirectory)
$reportPath = Join-Path $OutputDirectory 'report.json'

function Save-Json([string]$Path, $Value) {
    [IO.File]::WriteAllText($Path, (ConvertTo-Json -InputObject $Value -Depth 30), $utf8)
}
function Get-Runtime {
    Invoke-RestMethod "$ollama/api/ps" -TimeoutSec 20
}
function Assert-Empty($Snapshot) {
    if (@($Snapshot.models).Count -ne 0) { throw 'Expected no resident models.' }
}
function Assert-P01($Snapshot) {
    $models = @($Snapshot.models)
    if ($models.Count -ne 1 -or $models[0].name -cne $model -or $models[0].digest -cne $digest) {
        throw 'Unexpected resident model or digest.'
    }
    if ($models[0].size_vram -ne 0 -or $models[0].context_length -ne 4096 -or $models[0].runner -cne 'llamacpp') {
        throw 'CPU-only/context/runner validation failed.'
    }
}
function Reset-P01 {
    $snapshot = Get-Runtime
    $models = @($snapshot.models)
    if ($models.Count -eq 0) { return }
    if ($models.Count -ne 1 -or $models[0].name -cne $model -or $models[0].digest -cne $digest) {
        throw 'Refusing to unload an unrelated or ambiguous model.'
    }
    $null = Invoke-RestMethod "$ollama/api/generate" -Method Post -ContentType 'application/json' `
        -Body (@{ model = $model; keep_alive = 0; stream = $false } | ConvertTo-Json -Compress) -TimeoutSec 30
    for ($i = 0; $i -lt 80; $i++) {
        $snapshot = Get-Runtime
        if (@($snapshot.models).Count -eq 0) { return }
        if (@($snapshot.models).Count -ne 1 -or $snapshot.models[0].name -cne $model -or $snapshot.models[0].digest -cne $digest) {
            throw 'Unexpected model appeared during unload.'
        }
        Start-Sleep -Milliseconds 250
    }
    throw 'Model unload was not confirmed.'
}
function Invoke-Post([string]$Url, [byte[]]$Bytes, [string]$Path) {
    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Post, $Url)
    $request.Content = [Net.Http.ByteArrayContent]::new($Bytes)
    $request.Content.Headers.ContentType = [Net.Http.Headers.MediaTypeHeaderValue]::new('application/json')
    $cts = [Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(300))
    $response = $null
    $stream = $null
    $body = [IO.MemoryStream]::new()
    try {
        $response = $client.SendAsync($request, [Net.Http.HttpCompletionOption]::ResponseHeadersRead, $cts.Token).GetAwaiter().GetResult()
        $stream = $response.Content.ReadAsStreamAsync($cts.Token).GetAwaiter().GetResult()
        $buffer = [byte[]]::new(8192)
        while ($true) {
            $read = $stream.ReadAsync($buffer, 0, $buffer.Length, $cts.Token).GetAwaiter().GetResult()
            if ($read -eq 0) { break }
            if ($body.Length + $read -gt 8MB) { throw 'Client response exceeded capture limit.' }
            $body.Write($buffer, 0, $read)
        }
        return [ordered]@{
            statusCode = [int]$response.StatusCode
            contentType = $response.Content.Headers.ContentType.MediaType
        }
    }
    finally {
        [IO.File]::WriteAllBytes($Path, $body.ToArray())
        $body.Dispose()
        if ($null -ne $stream) { $stream.Dispose() }
        if ($null -ne $response) { $response.Dispose() }
        $request.Dispose()
        $cts.Dispose()
    }
}
function Get-Hash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Get-NativeText([string]$Path, [string]$ContentType) {
    $text = [Text.StringBuilder]::new()
    $terminal = $null
    $raw = [IO.File]::ReadAllText($Path, $utf8)
    if ($ContentType -like 'application/x-ndjson*') {
        $records = @($raw -split "`n" | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    } elseif ($ContentType -like 'application/json*') {
        $records = @($raw)
    } else { throw "Unexpected native content type: $ContentType" }
    foreach ($line in $records) {
        if ($null -ne $terminal) { throw 'Native object after done.' }
        $record = ConvertFrom-Json -InputObject $line -AsHashtable
        if ($record -isnot [System.Collections.IDictionary] -or $record.Contains('error') -or $record['model'] -cne $model -or $record['done'] -isnot [bool]) {
            throw 'Invalid native response object.'
        }
        $message = $record['message']
        if ($null -ne $message) {
            if ($message -isnot [System.Collections.IDictionary] -or $message['role'] -cne 'assistant') { throw 'Invalid native message.' }
            if ($null -ne $message['thinking'] -and $message['thinking'] -cne '') { throw 'Unexpected P01 thinking.' }
            if ($null -ne $message['content']) {
                if ($message['content'] -isnot [string]) { throw 'Invalid native content.' }
                $null = $text.Append($message['content'])
            }
        }
        if ($record['done']) { $terminal = $record }
    }
    if ($null -eq $terminal -or $terminal['done_reason'] -cne 'stop' -or [string]::IsNullOrWhiteSpace($text.ToString())) {
        throw 'Native response did not complete with text.'
    }
    foreach ($field in @('total_duration', 'load_duration', 'prompt_eval_count', 'prompt_eval_duration', 'eval_count', 'eval_duration')) {
        if ($null -eq $terminal[$field] -or ($terminal[$field] -isnot [int] -and $terminal[$field] -isnot [long]) -or $terminal[$field] -lt 0) { throw "Missing or invalid native metric: $field" }
    }
    return [ordered]@{ text = $text.ToString(); terminal = $terminal; recordCount = $records.Count }
}
function Get-AppText([string]$Path, [string]$Mode, [string]$ContentType) {
    $raw = [IO.File]::ReadAllText($Path, $utf8)
    if ($Mode -eq 'Buffered') {
        if ($ContentType -cne 'application/json') { throw 'Expected application/json.' }
        $data = ConvertFrom-Json -InputObject $raw -AsHashtable
        if ($data -isnot [System.Collections.IDictionary] -or $data['response'] -isnot [string] -or [string]::IsNullOrWhiteSpace($data['response'])) { throw 'Invalid buffered response.' }
        return $data['response']
    }
    if ($ContentType -cne 'text/event-stream') { throw 'Expected text/event-stream.' }
    $text = [Text.StringBuilder]::new()
    $completed = $false
    $frames = $raw.Replace("`r`n", "`n") -split "`n`n"
    foreach ($frame in $frames) {
        if ($frame -ceq '') { continue }
        if ($completed) { throw 'SSE event after completed.' }
        $lines = $frame -split "`n"
        if ($lines.Count -ne 2 -or -not $lines[0].StartsWith('event: ') -or -not $lines[1].StartsWith('data: ')) { throw 'Invalid SSE frame.' }
        $data = ConvertFrom-Json -InputObject ($lines[1].Substring(6)) -AsHashtable
        if ($data -isnot [System.Collections.IDictionary]) { throw 'Invalid SSE JSON.' }
        switch -CaseSensitive ($lines[0].Substring(7)) {
            'delta' {
                if ($data['text'] -isnot [string] -or $data['text'].Length -eq 0) { throw 'Invalid SSE delta.' }
                $null = $text.Append($data['text'])
            }
            'completed' {
                if ($data.Count -ne 0) { throw 'Invalid completed event.' }
                $completed = $true
            }
            default { throw "Unexpected SSE event: $($lines[0])" }
        }
    }
    if (-not $completed -or (-not $raw.EndsWith("`n`n") -and -not $raw.EndsWith("`r`n`r`n")) -or [string]::IsNullOrWhiteSpace($text.ToString())) { throw 'Incomplete SSE response.' }
    return $text.ToString()
}
function Get-Capture([int]$Index, [string]$Destination) {
    # Wait for the relay's manifest (written last), not for a timing sample.
    $source = Join-Path $captureRoot ('{0:D4}' -f $Index)
    for ($i = 0; $i -lt 100; $i++) {
        $status = Invoke-RestMethod "$relay/__benchmark/health" -TimeoutSec 5
        if ($status.captureDirectory -cne $captureRoot -or $status.captureCount -gt $Index) { throw 'Unexpected relay session or extra upstream call.' }
        if (-not $status.active -and $status.captureCount -eq $Index -and (Test-Path -LiteralPath "$source/capture.json")) { break }
        Start-Sleep -Milliseconds 100
    }
    if ($status.active -or $status.captureCount -ne $Index -or -not (Test-Path -LiteralPath "$source/capture.json")) { throw 'Expected exactly one completed relay capture.' }
    Copy-Item -LiteralPath $source -Destination $Destination -Recurse
    $capture = Get-Content -LiteralPath "$Destination/capture.json" -Raw | ConvertFrom-Json
    if ($capture.index -ne $Index -or $capture.upstreamStatus -ne 200 -or -not $capture.bodyReadComplete -or $null -ne $capture.error) { throw 'Relay capture failed.' }
    foreach ($pair in @(@{ file='request.json'; hash=$capture.requestSha256 }, @{ file='effective-request.json'; hash=$capture.effectiveRequestSha256 }, @{ file='response.body'; hash=$capture.responseSha256 })) {
        if ((Get-Hash "$Destination/$($pair.file)") -cne $pair.hash) { throw 'Relay hash mismatch.' }
    }
    return $capture
}
function Assert-Request([string]$Directory) {
    $original = Get-Content -LiteralPath "$Directory/request.json" -Raw | ConvertFrom-Json -AsHashtable
    $effective = Get-Content -LiteralPath "$Directory/effective-request.json" -Raw | ConvertFrom-Json -AsHashtable
    if ($original['model'] -cne $model -or @($original['messages']).Count -ne 1 -or $original['messages'][0]['role'] -cne 'user' -or $original['messages'][0]['content'] -cne $prompt) { throw 'Unexpected upstream model/messages.' }
    $options = $original['options']
    foreach ($pair in @(@{name='num_ctx'; value=4096}, @{name='num_predict'; value=256}, @{name='temperature'; value=0}, @{name='top_p'; value=0.9}, @{name='top_k'; value=40}, @{name='seed'; value=42})) {
        if ($null -eq $options[$pair.name] -or [Math]::Abs([double]$options[$pair.name] - $pair.value) -gt 0.000001) { throw "Unexpected upstream option: $($pair.name)" }
    }
    if ($effective['options']['num_gpu'] -ne 0) { throw 'Expected effective num_gpu = 0.' }
    # The relay may only insert num_gpu=0, not change other semantic values.
    $original['options']['num_gpu'] = 0
    # Both parsers preserve the original key order; JSON escapes may differ.
    $a = ConvertTo-Json -InputObject $original -Depth 30 -Compress
    $b = ConvertTo-Json -InputObject $effective -Depth 30 -Compress
    if ($a -cne $b) { throw 'Unexpected effective request transformation.' }
    return $effective
}

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$head = (& git -C $repoRoot rev-parse HEAD | Out-String).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot determine Git revision.' }
$gitStatus = @(& git -C $repoRoot status --porcelain)
if ($LASTEXITCODE -ne 0) { throw 'Cannot determine Git status.' }
$report = [ordered]@{
    schemaVersion = 1; kind = 'application-benchmark-probe'; phase = 'Calibration'
    recordedAtUtc = [DateTimeOffset]::UtcNow.ToString('o'); completedAtUtc = $null
    gitCommit = $head; gitDirty = ($gitStatus.Count -gt 0)
    scriptSha256 = (Get-Hash $PSCommandPath)
    relaySourceSha256 = (Get-Hash (Join-Path $PSScriptRoot 'OllamaBenchmarkRelay/Program.cs'))
    expectedServerVersion = $ExpectedServerVersion; serverVersion = $null
    model = $model; digest = $digest; apiEndpoint = $api; relayEndpoint = $relay
    ollamaEndpoint = $ollama; captureRoot = $null; options = @{temperature=0; topP=0.9; topK=40; seed=42; maxOutputTokens=256}
    prompt = $prompt; results = [Collections.Generic.List[object]]::new()
    runError = $null; cleanupError = $null; passed = $false
}
$client = $null
$ownsRuntime = $false
try {
    $report.serverVersion = (Invoke-RestMethod "$ollama/api/version" -TimeoutSec 20).version
    if ($report.serverVersion -cne $ExpectedServerVersion) { throw 'Unexpected Ollama server version.' }
    $tags = Invoke-RestMethod "$ollama/api/tags" -TimeoutSec 20
    $matching = @($tags.models | Where-Object { $_.name -ceq $model })
    if ($matching.Count -ne 1 -or $matching[0].digest -cne $digest) { throw 'Model digest mismatch.' }
    Assert-Empty (Get-Runtime)
    $relayStatus = Invoke-RestMethod "$relay/__benchmark/health" -TimeoutSec 20
    if ($relayStatus.service -cne 'OllamaBenchmarkRelay' -or $relayStatus.upstream -cne $ollama -or $relayStatus.model -cne $model -or $relayStatus.captureCount -ne 0 -or $relayStatus.active) { throw 'Start a fresh relay before calibration.' }
    $captureRoot = $relayStatus.captureDirectory
    $report.captureRoot = $captureRoot
    $health = Invoke-RestMethod "$api/api/health" -TimeoutSec 20
    if ($health.service -cne 'AgenticAI.Api' -or $health.status -cne 'ok') { throw 'Unexpected application health response.' }
    $handler = [Net.Http.SocketsHttpHandler]::new()
    $handler.UseProxy = $false; $handler.AllowAutoRedirect = $false
    $handler.ConnectTimeout = [TimeSpan]::FromSeconds(5); $handler.MaxResponseDrainSize = 0
    $client = [Net.Http.HttpClient]::new($handler, $true)
    $client.Timeout = [Threading.Timeout]::InfiniteTimeSpan
    $payload = $utf8.GetBytes((ConvertTo-Json -InputObject @{message=$prompt; options=$report.options} -Depth 10 -Compress))
    $index = 0
    foreach ($mode in @('Buffered', 'Streaming')) {
        $appDirectory = Join-Path $OutputDirectory "$mode-Application"
        $nativeDirectory = Join-Path $OutputDirectory "$mode-Replay"
        $null = [IO.Directory]::CreateDirectory($appDirectory)
        $null = [IO.Directory]::CreateDirectory($nativeDirectory)
        $endpoint = if ($mode -eq 'Buffered') { "$api/api/chat" } else { "$api/api/chat/stream" }
        $before = Get-Runtime
        Assert-Empty $before
        Save-Json "$appDirectory/runtime-before.json" $before
        [IO.File]::WriteAllBytes("$appDirectory/client-request.json", $payload)
        $ownsRuntime = $true
        $appResponse = Invoke-Post $endpoint $payload "$appDirectory/client-response.body"
        $index++
        $appCapture = Get-Capture $index "$appDirectory/upstream"
        $after = Get-Runtime
        Save-Json "$appDirectory/runtime-after.json" $after
        Assert-P01 $after
        $effective = Assert-Request "$appDirectory/upstream"
        if ($appResponse.statusCode -ne 200) { throw 'Application request failed.' }
        $appText = Get-AppText "$appDirectory/client-response.body" $mode $appResponse.contentType
        $upstream = Get-NativeText "$appDirectory/upstream/response.body" $appCapture.contentType
        if ($appText -cne $upstream.text) { throw 'Application text differs from its upstream response.' }
        Reset-P01
        $before = Get-Runtime
        Assert-Empty $before
        Save-Json "$nativeDirectory/runtime-before.json" $before
        $replayBytes = [IO.File]::ReadAllBytes("$appDirectory/upstream/request.json")
        [IO.File]::WriteAllBytes("$nativeDirectory/client-request.json", $replayBytes)
        $nativeResponse = Invoke-Post "$relay/api/chat" $replayBytes "$nativeDirectory/client-response.body"
        $index++
        $nativeCapture = Get-Capture $index "$nativeDirectory/upstream"
        $after = Get-Runtime
        Save-Json "$nativeDirectory/runtime-after.json" $after
        Assert-P01 $after
        if ($nativeResponse.statusCode -ne 200 -or $nativeCapture.requestSha256 -cne $appCapture.requestSha256 -or $nativeCapture.effectiveRequestSha256 -cne $appCapture.effectiveRequestSha256) { throw 'Request replay mismatch.' }
        if ((Get-Hash "$nativeDirectory/client-response.body") -cne $nativeCapture.responseSha256) { throw 'Relay response entity mismatch.' }
        $native = Get-NativeText "$nativeDirectory/upstream/response.body" $nativeCapture.contentType
        Reset-P01
        $report.results.Add([ordered]@{
            mode = $mode; appStatus = $appResponse.statusCode; replayStatus = $nativeResponse.statusCode
            appContentType = $appResponse.contentType; replayContentType = $nativeResponse.contentType
            upstreamContentType = $appCapture.contentType
            applicationClientRequestSha256 = (Get-Hash "$appDirectory/client-request.json")
            applicationClientResponseSha256 = (Get-Hash "$appDirectory/client-response.body")
            replayClientRequestSha256 = (Get-Hash "$nativeDirectory/client-request.json")
            replayClientResponseSha256 = (Get-Hash "$nativeDirectory/client-response.body")
            actualUpstreamStream = $effective['stream']; originalRequestSha256 = $appCapture.requestSha256
            effectiveRequestSha256 = $appCapture.effectiveRequestSha256; cpuOptionInserted = $appCapture.cpuOptionInserted
            requestReplayEqual = $true; applicationMatchesOwnUpstream = $true
            applicationText = $appText; replayText = $native.text; applicationReplayTextEqual = ($appText -ceq $native.text)
            applicationNativeTerminal = $upstream.terminal; replayNativeTerminal = $native.terminal
            applicationDirectory = "$mode-Application"; replayDirectory = "$mode-Replay"
        })
        Save-Json $reportPath $report
        Write-Host "$mode calibration: request replay PASS; application/upstream text PASS."
    }
    $finalVersion = (Invoke-RestMethod "$ollama/api/version" -TimeoutSec 20).version
    if ($finalVersion -cne $ExpectedServerVersion) { throw 'Ollama version changed during calibration.' }
    $report.passed = $true
}
catch {
    $report.runError = $_.Exception.Message
    throw
}
finally {
    if ($ownsRuntime) {
        try { Reset-P01 } catch { $report.cleanupError = $_.Exception.Message; $report.passed = $false; Write-Warning $report.cleanupError }
    }
    if ($null -ne $client) { $client.Dispose() }
    $report.completedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
    Save-Json $reportPath $report
    Write-Host "Report: $reportPath"
}
[pscustomobject]@{ passed=$report.passed; completedModes=$report.results.Count; runError=$report.runError; cleanupError=$report.cleanupError } | Format-List
if (-not $report.passed) { throw 'Calibration failed.' }
