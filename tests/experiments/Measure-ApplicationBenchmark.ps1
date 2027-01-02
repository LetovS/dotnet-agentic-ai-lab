#requires -Version 7.4
<#
.SYNOPSIS
    Paired application / native replay benchmark, with deferred relay capture.
.DESCRIPTION
    P01 only. Each prompt/mode has an application discovery call. Each arm
    is warmed with its exact request immediately before measurement. Timing
    ends at client EOF; parsing, hashing, persistence and validation follow.
#>
[CmdletBinding()]
param(
    [ValidateSet('Smoke','Pilot','Measurement')][string]$Phase = 'Smoke',
    [ValidateSet('Buffered','Streaming')][string[]]$Modes = @('Buffered','Streaming'),
    [ValidateRange(1,5)][int]$PromptCount = 1,
    [ValidateRange(1,10)][int]$PairsPerPrompt = 1,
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
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$generationOptions = [ordered]@{ temperature=0; topP=0.9; topK=40; seed=42; maxOutputTokens=256 }
$prompts = @(
    [ordered]@{id='Q01'; text="Explain the difference between HTTP 502 and HTTP 503`nin exactly two short sentences."}
    [ordered]@{id='Q02'; text='What is 17 multiplied by 23? Return only the integer.'}
    [ordered]@{id='Q03'; text='Context: Service Atlas allows two retries after the initial attempt. Service Cedar does not retry. Based only on this context, how many total attempts may Atlas make? Answer with one integer.'}
    [ordered]@{id='Q04'; text='Explain why a cancellation token should be passed to asynchronous I/O. Answer in exactly two concise bullet points.'}
    [ordered]@{id='Q05'; text='Return the following identifiers in alphabetical order, separated by commas and no other text: delta, alpha, gamma, beta.'}
) | Select-Object -First $PromptCount
$prompts = @($prompts)
if (@($Modes | Select-Object -Unique).Count -ne $Modes.Count) { throw 'Duplicate modes are not allowed.' }
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $env:TEMP ("application-benchmark-{0}-{1}" -f (Get-Date -Format 'yyyyMMdd-HHmmss'), [Guid]::NewGuid().ToString('N').Substring(0,8))
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Output directory already exists.' }
$null = [IO.Directory]::CreateDirectory($OutputDirectory)
$reportPath = Join-Path $OutputDirectory 'report.json'
$script:captureIndex = 0

function Save-Json([string]$Path, $Value) {
    [IO.File]::WriteAllText($Path, (ConvertTo-Json -InputObject $Value -Depth 40), $utf8)
}
function Get-Hash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Get-Runtime { Invoke-RestMethod "$ollama/api/ps" -TimeoutSec 20 }
function Assert-Empty($Snapshot) {
    if (@($Snapshot.models).Count -ne 0) { throw 'Expected no resident models.' }
}
function Assert-P01($Snapshot) {
    $models = @($Snapshot.models)
    if ($models.Count -ne 1 -or $models[0].name -cne $model -or $models[0].digest -cne $digest) { throw 'Unexpected resident model or digest.' }
    if ($models[0].size_vram -ne 0 -or $models[0].context_length -ne 4096 -or $models[0].runner -cne 'llamacpp') { throw 'CPU-only/context/runner validation failed.' }
}
function Reset-P01 {
    $snapshot = Get-Runtime
    $models = @($snapshot.models)
    if ($models.Count -eq 0) { return }
    if ($models.Count -ne 1 -or $models[0].name -cne $model -or $models[0].digest -cne $digest) { throw 'Refusing to unload an unrelated or ambiguous model.' }
    $null = Invoke-RestMethod "$ollama/api/generate" -Method Post -ContentType 'application/json' `
        -Body (@{model=$model; keep_alive=0; stream=$false} | ConvertTo-Json -Compress) -TimeoutSec 30
    for ($i=0; $i -lt 80; $i++) {
        $snapshot = Get-Runtime
        if (@($snapshot.models).Count -eq 0) { return }
        if (@($snapshot.models).Count -ne 1 -or $snapshot.models[0].name -cne $model -or $snapshot.models[0].digest -cne $digest) { throw 'Unexpected model appeared during unload.' }
        Start-Sleep -Milliseconds 250
    }
    throw 'Model unload was not confirmed.'
}
function Assert-Version {
    if ((Invoke-RestMethod "$ollama/api/version" -TimeoutSec 20).version -cne $ExpectedServerVersion) { throw 'Ollama version mismatch.' }
}
function Get-RelayStatus {
    $status = Invoke-RestMethod "$relay/__benchmark/health" -TimeoutSec 5
    if ($status.service -cne 'OllamaBenchmarkRelay' -or $status.upstream -cne $ollama -or $status.model -cne $model -or $status.captureMode -cne 'deferred-v1') { throw 'Expected a deferred-v1 benchmark relay.' }
    return $status
}
function Assert-RelayIdle {
    $status = Get-RelayStatus
    if ($status.captureDirectory -cne $captureRoot -or $status.captureCount -ne $script:captureIndex -or $status.active -or $null -ne $status.pendingCaptureIndex) { throw 'Unexpected relay session, call count or pending capture.' }
}
function Get-Capture([int]$Index,[string]$Destination) {
    for ($i=0; $i -lt 100; $i++) {
        $status = Get-RelayStatus
        if ($status.captureDirectory -cne $captureRoot -or $status.captureCount -gt $Index) { throw 'Unexpected relay session or extra upstream call.' }
        if (-not $status.active -and $status.captureCount -eq $Index -and $status.pendingCaptureIndex -eq $Index) { break }
        Start-Sleep -Milliseconds 100
    }
    if ($status.active -or $status.captureCount -ne $Index -or $status.pendingCaptureIndex -ne $Index) { throw 'Expected exactly one completed pending relay capture.' }
    $source = Join-Path $captureRoot ('{0:D4}' -f $Index)
    if (Test-Path -LiteralPath $source) { throw 'Capture persisted before explicit persistence.' }
    $persisted = Invoke-RestMethod "$relay/__benchmark/persist/$Index" -Method Post -TimeoutSec 30
    if (-not $persisted.persisted -or $persisted.index -ne $Index) { throw 'Relay persistence failed.' }
    Copy-Item -LiteralPath $source -Destination $Destination -Recurse
    $capture = Get-Content -LiteralPath "$Destination/capture.json" -Raw | ConvertFrom-Json
    if ($capture.index -ne $Index -or $capture.upstreamStatus -ne 200 -or -not $capture.bodyReadComplete -or $null -ne $capture.error) { throw 'Relay capture failed.' }
    foreach ($pair in @(@{file='request.json';hash=$capture.requestSha256},@{file='effective-request.json';hash=$capture.effectiveRequestSha256},@{file='response.body';hash=$capture.responseSha256})) {
        if ((Get-Hash "$Destination/$($pair.file)") -cne $pair.hash) { throw 'Relay hash mismatch.' }
    }
    Assert-RelayIdle
    return $capture
}
function Assert-Request([string]$Directory,[string]$Prompt,[string]$Mode) {
    $original = Get-Content -LiteralPath "$Directory/request.json" -Raw | ConvertFrom-Json -AsHashtable
    $effective = Get-Content -LiteralPath "$Directory/effective-request.json" -Raw | ConvertFrom-Json -AsHashtable
    if ($original.Count -ne 5 -or $original['model'] -cne $model -or @($original['messages']).Count -ne 1 -or $original['messages'][0].Count -ne 2 -or $original['messages'][0]['role'] -cne 'user' -or $original['messages'][0]['content'] -cne $Prompt -or $original['CustomHeaders'] -isnot [System.Collections.IDictionary] -or $original['CustomHeaders'].Count -ne 0 -or $original['stream'] -isnot [bool] -or $original['stream'] -ne ($Mode -eq 'Streaming')) { throw 'Upstream contract differs from calibration.' }
    $options = $original['options']
    if ($options -isnot [System.Collections.IDictionary] -or $options.Count -ne 6) { throw 'Unexpected upstream options.' }
    foreach ($pair in @(@{name='num_ctx';value=4096},@{name='num_predict';value=256},@{name='temperature';value=0},@{name='top_p';value=0.9},@{name='top_k';value=40},@{name='seed';value=42})) {
        if ($null -eq $options[$pair.name] -or [Math]::Abs([double]$options[$pair.name] - $pair.value) -gt 0.000001) { throw "Unexpected upstream option: $($pair.name)" }
    }
    if ($effective['options']['num_gpu'] -ne 0) { throw 'Expected effective num_gpu = 0.' }
    $original['options']['num_gpu'] = 0
    if ((ConvertTo-Json -InputObject $original -Depth 30 -Compress) -cne (ConvertTo-Json -InputObject $effective -Depth 30 -Compress)) { throw 'Unexpected effective request transformation.' }
}

# Timed section only reads bytes and records monotonic read-completion timestamps.
# UTF-8/JSON decoding, disk writes, hashing and relay persistence follow EOF.
function Invoke-TimedPost([string]$Url,[byte[]]$Bytes,[string]$Directory,$Row) {
    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Post,$Url)
    $request.Content = [Net.Http.ByteArrayContent]::new($Bytes)
    $request.Content.Headers.ContentType = [Net.Http.Headers.MediaTypeHeaderValue]::new('application/json')
    $cts = [Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(300))
    $response = $null; $stream = $null
    $body = [IO.MemoryStream]::new()
    $reads = [Collections.Generic.List[object]]::new()
    $buffer = [byte[]]::new(8192)
    $clock = [Diagnostics.Stopwatch]::StartNew()
    try {
        $Row.requestAttempted = $true
        $response = $client.SendAsync($request,[Net.Http.HttpCompletionOption]::ResponseHeadersRead,$cts.Token).GetAwaiter().GetResult()
        $Row.headersMs = $clock.Elapsed.TotalMilliseconds
        $Row.statusCode = [int]$response.StatusCode
        $Row.contentType = $response.Content.Headers.ContentType.MediaType
        $stream = $response.Content.ReadAsStreamAsync($cts.Token).GetAwaiter().GetResult()
        while ($true) {
            $read = $stream.ReadAsync($buffer,0,$buffer.Length,$cts.Token).GetAwaiter().GetResult()
            $observed = $clock.Elapsed.TotalMilliseconds
            if ($read -eq 0) {
                $Row.totalMs = $observed
                $Row.bodyReadComplete = $true
                break
            }
            if ($body.Length + $read -gt 8MB) { throw 'Client response exceeded capture limit.' }
            $body.Write($buffer,0,$read)
            $reads.Add([ordered]@{endOffset=$body.Length; observedMs=$observed})
        }
    }
    finally {
        $clock.Stop()
        if ($null -eq $Row.totalMs) { $Row.totalMs = $clock.Elapsed.TotalMilliseconds }
        [IO.File]::WriteAllBytes("$Directory/client-response.body",$body.ToArray())
        Save-Json "$Directory/client-reads.json" @($reads.ToArray())
        $body.Dispose()
        if ($null -ne $stream) { $stream.Dispose() }
        if ($null -ne $response) { $response.Dispose() }
        $request.Dispose(); $cts.Dispose()
    }
    if ($Row.statusCode -ne 200) { throw "Unexpected HTTP status $($Row.statusCode)." }
}

function Get-NativeText([string]$Path,[string]$ContentType) {
    $text = [Text.StringBuilder]::new()
    $terminal = $null
    $raw = [IO.File]::ReadAllText($Path,$utf8)
    if ($ContentType -like 'application/x-ndjson*') {
        $records = @($raw -split "`n" | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    } elseif ($ContentType -like 'application/json*') { $records = @($raw) }
    else { throw "Unexpected native content type: $ContentType" }
    foreach ($line in $records) {
        if ($null -ne $terminal) { throw 'Native object after done.' }
        $record = ConvertFrom-Json -InputObject $line -AsHashtable
        if ($record -isnot [System.Collections.IDictionary] -or $record.Contains('error') -or $record['model'] -cne $model -or $record['done'] -isnot [bool]) { throw 'Invalid native response object.' }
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
    if ($null -eq $terminal -or $terminal['done_reason'] -cnotin @('stop','length') -or [string]::IsNullOrWhiteSpace($text.ToString())) { throw 'Native response did not complete with text.' }
    foreach ($field in @('total_duration','load_duration','prompt_eval_count','prompt_eval_duration','prompt_eval_cached_count','eval_count','eval_duration')) {
        if (($terminal[$field] -isnot [int] -and $terminal[$field] -isnot [long]) -or $terminal[$field] -lt 0) { throw "Missing or invalid native metric: $field" }
    }
    if ($terminal['prompt_eval_cached_count'] -gt $terminal['prompt_eval_count'] -or $terminal['eval_count'] -le 0 -or $terminal['eval_duration'] -le 0) { throw 'Inconsistent native metrics.' }
    return [ordered]@{text=$text.ToString();terminal=$terminal;recordCount=$records.Count}
}

# Each line/frame is associated with the read which delivered its final byte.
# All offsets are byte offsets (not UTF-16 indices); CRLF is supported.
function Get-ObservedFrames([string]$Directory,[string]$Protocol,$Row) {
    $bytes = [IO.File]::ReadAllBytes("$Directory/client-response.body")
    $reads = @(Get-Content -LiteralPath "$Directory/client-reads.json" -Raw | ConvertFrom-Json)
    $readIndex = 0; $start = 0
    $lines = [Collections.Generic.List[string]]::new()
    $frames = [Collections.Generic.List[object]]::new()
    for ($i=0; $i -lt $bytes.Length; $i++) {
        if ($bytes[$i] -ne 10) { continue }
        $line = $utf8.GetString($bytes,$start,$i-$start).TrimEnd([char]13)
        $start = $i+1
        while ($readIndex -lt $reads.Count -and $reads[$readIndex].endOffset -lt $start) { $readIndex++ }
        if ($readIndex -ge $reads.Count) { throw 'Missing read checkpoint.' }
        $observed = $reads[$readIndex].observedMs
        if ($Protocol -eq 'SSE') {
            if ($line.Length -ne 0) { $lines.Add($line); continue }
            if ($lines.Count -gt 0) {
                $frames.Add([ordered]@{lines=$lines.ToArray();observedMs=$observed})
                $lines.Clear()
            }
        } elseif (-not [string]::IsNullOrWhiteSpace($line)) {
            $frames.Add([ordered]@{lines=@($line);observedMs=$observed})
        }
    }
    if ($Protocol -eq 'SSE') {
        if ($lines.Count -ne 0 -or $start -ne $bytes.Length) { throw 'Incomplete SSE frame.' }
    } elseif ($start -lt $bytes.Length) {
        $line = $utf8.GetString($bytes,$start,$bytes.Length-$start)
        if (-not [string]::IsNullOrWhiteSpace($line)) { $frames.Add([ordered]@{lines=@($line);observedMs=$Row.totalMs}) }
    }
    return ,($frames.ToArray())
}
function Read-ClientText([string]$Directory,[string]$Mode,[string]$Arm,$Row) {
    if ($Mode -eq 'Buffered') {
        if ($Row.contentType -cne 'application/json') { throw 'Expected buffered JSON.' }
        if ($Arm -eq 'Replay') { return (Get-NativeText "$Directory/client-response.body" $Row.contentType).text }
        $data = Get-Content -LiteralPath "$Directory/client-response.body" -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
        if ($data -isnot [System.Collections.IDictionary] -or $data['response'] -isnot [string] -or [string]::IsNullOrWhiteSpace($data['response'])) { throw 'Invalid buffered response.' }
        return $data['response']
    }
    $protocol = if ($Arm -eq 'Application') { 'SSE' } else { 'NDJSON' }
    $expectedType = if ($Arm -eq 'Application') { 'text/event-stream' } else { 'application/x-ndjson' }
    if ($Row.contentType -cne $expectedType) { throw "Expected $expectedType." }
    $frames = Get-ObservedFrames $Directory $protocol $Row
    $text = [Text.StringBuilder]::new()
    $decoded = [Collections.Generic.List[object]]::new()
    $terminal = $false
    foreach ($frame in $frames) {
        if ($terminal) { throw 'Frame after terminal.' }
        $fragment = ''
        if ($protocol -eq 'SSE') {
            if ($frame.lines.Count -ne 2 -or -not $frame.lines[0].StartsWith('event: ') -or -not $frame.lines[1].StartsWith('data: ')) { throw 'Invalid SSE frame.' }
            $data = ConvertFrom-Json -InputObject ($frame.lines[1].Substring(6)) -AsHashtable
            if ($data -isnot [System.Collections.IDictionary]) { throw 'Invalid SSE JSON.' }
            switch -CaseSensitive ($frame.lines[0].Substring(7)) {
                'delta' { if ($data['text'] -isnot [string] -or $data['text'].Length -eq 0) { throw 'Invalid SSE delta.' }; $fragment = $data['text'] }
                'completed' { if ($data.Count -ne 0) { throw 'Invalid completed event.' }; $terminal = $true }
                default { throw "Unexpected SSE event: $($frame.lines[0])" }
            }
        } else {
            $data = ConvertFrom-Json -InputObject $frame.lines[0] -AsHashtable
            # Full native validation is performed separately on identical relay bytes.
            if ($null -ne $data['message'] -and $null -ne $data['message']['content']) { $fragment = $data['message']['content'] }
            $terminal = $data['done']
        }
        if ($fragment.Length -gt 0) {
            if ($null -eq $Row.firstContentMs) { $Row.firstContentMs = $frame.observedMs }
            if ($null -eq $Row.firstNonWhitespaceContentMs -and -not [string]::IsNullOrWhiteSpace($fragment)) { $Row.firstNonWhitespaceContentMs = $frame.observedMs }
            $null = $text.Append($fragment)
        }
        if ($terminal) { $Row.terminalMs = $frame.observedMs }
        $decoded.Add([ordered]@{index=$decoded.Count+1;observedMs=$frame.observedMs;contentChars=$fragment.Length;terminal=$terminal})
    }
    if (-not $terminal -or [string]::IsNullOrWhiteSpace($text.ToString())) { throw 'Incomplete stream.' }
    $Row.frameCount = $decoded.Count
    Save-Json "$Directory/client-frames.json" @($decoded.ToArray())
    return $text.ToString()
}

function Invoke-Sample([string]$Mode,$Prompt,[string]$Arm,[string]$SamplePhase,[int]$PairIndex,[byte[]]$Payload,$Reference,[bool]$ExpectResident) {
    $index = $script:captureIndex+1
    $relative = 'samples/{0:D4}-{1}-{2}-{3}-{4}' -f $index,$Mode,$Prompt.id,$Arm,$SamplePhase
    $directory = Join-Path $OutputDirectory $relative
    $null = [IO.Directory]::CreateDirectory($directory)
    $row = [ordered]@{
        index=$index;mode=$Mode;promptId=$Prompt.id;arm=$Arm;samplePhase=$SamplePhase;pairIndex=$PairIndex;sampleDirectory=$relative
        expectResident=$ExpectResident;startedAtUtc=[DateTimeOffset]::UtcNow.ToString('o');requestAttempted=$false
        statusCode=$null;contentType=$null;headersMs=$null;firstContentMs=$null;firstNonWhitespaceContentMs=$null;terminalMs=$null;totalMs=$null;frameCount=$null
        bodyReadComplete=$false;protocolComplete=$false;environmentValid=$false;requestMatched=$false;measurementValid=$false
        clientRequestSha256=$null;clientResponseSha256=$null;originalRequestSha256=$null;effectiveRequestSha256=$null;upstreamResponseSha256=$null
        native=$null;nativeTotalMs=$null;clientMinusNativeMs=$null;runtimeSizeBytes=$null;contentChars=$null;error=$null
    }
    $report.results.Add($row)
    try {
        Assert-RelayIdle
        $before = Get-Runtime
        Save-Json "$directory/runtime-before.json" $before
        if ($ExpectResident) { Assert-P01 $before } else { Assert-Empty $before }
        [IO.File]::WriteAllBytes("$directory/client-request.json",$Payload)
        $row.clientRequestSha256 = Get-Hash "$directory/client-request.json"
        $url = if ($Arm -eq 'Replay') { "$relay/api/chat" } elseif ($Mode -eq 'Buffered') { "$api/api/chat" } else { "$api/api/chat/stream" }
        $script:captureIndex = $index
        Invoke-TimedPost $url $Payload $directory $row
        $row.clientResponseSha256 = Get-Hash "$directory/client-response.body"
        $capture = Get-Capture $index "$directory/upstream"
        $row.originalRequestSha256 = $capture.requestSha256
        $row.effectiveRequestSha256 = $capture.effectiveRequestSha256
        $row.upstreamResponseSha256 = $capture.responseSha256
        $after = Get-Runtime
        Save-Json "$directory/runtime-after.json" $after
        Assert-P01 $after
        $row.environmentValid = $true
        $row.runtimeSizeBytes = $after.models[0].size
        Assert-Request "$directory/upstream" $Prompt.text $Mode
        if ($null -ne $Reference -and ($row.originalRequestSha256 -cne $Reference.originalRequestSha256 -or $row.effectiveRequestSha256 -cne $Reference.effectiveRequestSha256)) { throw 'Request differs from discovery capture.' }
        $row.requestMatched = $true
        $expectedNative = if ($Mode -eq 'Buffered') { 'application/json' } else { 'application/x-ndjson' }
        if ($capture.contentType -notlike "$expectedNative*") { throw 'Unexpected provider streaming mode.' }
        if ($Arm -eq 'Replay' -and ($row.clientRequestSha256 -cne $row.originalRequestSha256 -or $row.clientResponseSha256 -cne $row.upstreamResponseSha256)) { throw 'Replay entity hash mismatch.' }
        $native = Get-NativeText "$directory/upstream/response.body" $capture.contentType
        $clientText = Read-ClientText $directory $Mode $Arm $row
        if ($clientText -cne $native.text) { throw 'Client text differs from its upstream response.' }
        Save-Json "$directory/decoded.json" ([ordered]@{content=$clientText;nativeRecordCount=$native.recordCount})
        $row.native = $native.terminal
        $row.nativeTotalMs = $native.terminal['total_duration']/1e6
        $row.clientMinusNativeMs = $row.totalMs-$row.nativeTotalMs
        $row.contentChars = $clientText.Length
        $row.protocolComplete = $true
        $row.measurementValid = $true
        Write-Host ('{0} {1} {2} {3}: total={4:F3} ms; TTFC={5}; valid=True' -f $Mode,$Prompt.id,$Arm,$SamplePhase,$row.totalMs,$row.firstContentMs)
        return [ordered]@{row=$row;text=$clientText;directory=$directory;originalRequestSha256=$row.originalRequestSha256;effectiveRequestSha256=$row.effectiveRequestSha256}
    }
    catch { $row.error = $_.Exception.Message; throw }
    finally { Save-Json "$directory/measurement.json" $row; Save-Json $reportPath $report }
}

function New-Pair([string]$Mode,$Prompt,[int]$PairIndex,[string[]]$Order,$Reference,[byte[]]$AppPayload,[byte[]]$ReplayPayload) {
    $measured = @{}; $warmups = @{}
    foreach ($arm in $Order) {
        $payload = if ($arm -eq 'Application') { $AppPayload } else { $ReplayPayload }
        $warmups[$arm] = Invoke-Sample $Mode $Prompt $arm 'warmup' $PairIndex $payload $Reference $true
        $measured[$arm] = Invoke-Sample $Mode $Prompt $arm 'measurement' $PairIndex $payload $Reference $true
    }
    $a = $measured['Application']; $r = $measured['Replay']
    $an = $a.row.native; $rn = $r.row.native
    $cacheEqual = $an['prompt_eval_cached_count'] -eq $rn['prompt_eval_cached_count']
    $promptEqual = $an['prompt_eval_count'] -eq $rn['prompt_eval_count']
    $outputEqual = $an['eval_count'] -eq $rn['eval_count']
    $textEqual = $a.text -ceq $r.text
    $aWarm = $warmups['Application']; $rWarm = $warmups['Replay']
    $warmupTextEqual = ($aWarm.text -ceq $a.text -and $rWarm.text -ceq $r.text)
    $positiveCache = ($an['prompt_eval_cached_count'] -gt 0 -and $rn['prompt_eval_cached_count'] -gt 0)
    $normalFinish = ($an['done_reason'] -ceq 'stop' -and $rn['done_reason'] -ceq 'stop' -and $aWarm.row.native['done_reason'] -ceq 'stop' -and $rWarm.row.native['done_reason'] -ceq 'stop')
    $comparable = $cacheEqual -and $promptEqual -and $outputEqual -and $textEqual -and $warmupTextEqual -and $positiveCache -and $normalFinish
    $ttfcDelta = if ($Mode -eq 'Streaming') { $a.row.firstContentMs-$r.row.firstContentMs } else { $null }
    $pair = [ordered]@{
        mode=$Mode;promptId=$Prompt.id;pairIndex=$PairIndex;order=$Order;applicationIndex=$a.row.index;replayIndex=$r.row.index
        applicationWarmupIndex=$aWarm.row.index;replayWarmupIndex=$rWarm.row.index
        effectiveRequestEqual=$true;promptCountEqual=$promptEqual;cachedCountEqual=$cacheEqual;positiveCache=$positiveCache;outputCountEqual=$outputEqual;textEqual=$textEqual;warmupTextEqual=$warmupTextEqual;normalFinish=$normalFinish;comparable=$comparable
        applicationTotalMs=$a.row.totalMs;replayTotalMs=$r.row.totalMs;clientDeltaMs=$a.row.totalMs-$r.row.totalMs
        nativeDeltaMs=$a.row.nativeTotalMs-$r.row.nativeTotalMs;residualDeltaMs=$a.row.clientMinusNativeMs-$r.row.clientMinusNativeMs;ttfcDeltaMs=$ttfcDelta
    }
    $report.pairs.Add($pair)
    Save-Json $reportPath $report
    Write-Host ('Pair {0} {1} #{2}: comparable={3}; client delta={4:F3} ms; residual delta={5:F3} ms' -f $Mode,$Prompt.id,$PairIndex,$comparable,$pair.clientDeltaMs,$pair.residualDeltaMs)
}

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$head = (& git -C $repoRoot rev-parse HEAD | Out-String).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot determine Git revision.' }
$gitStatus = @(& git -C $repoRoot status --porcelain)
if ($LASTEXITCODE -ne 0) { throw 'Cannot determine Git status.' }
$report = [ordered]@{
    schemaVersion=1;kind='application-benchmark';phase=$Phase;recordedAtUtc=[DateTimeOffset]::UtcNow.ToString('o');completedAtUtc=$null
    gitCommit=$head;gitDirty=($gitStatus.Count -gt 0);scriptSha256=(Get-Hash $PSCommandPath);relaySourceSha256=(Get-Hash (Join-Path $PSScriptRoot 'OllamaBenchmarkRelay/Program.cs'))
    powerShellVersion=$PSVersionTable.PSVersion.ToString();os=[Environment]::OSVersion.VersionString;logicalProcessors=[Environment]::ProcessorCount
    expectedServerVersion=$ExpectedServerVersion;serverVersion=$null;model=$model;digest=$digest;modelMetadata=$null;apiEndpoint=$api;relayEndpoint=$relay;ollamaEndpoint=$ollama;captureRoot=$null;captureMode='deferred-v1'
    condition='WarmRepeated';modes=$Modes;promptCount=$PromptCount;pairsPerPrompt=$PairsPerPrompt;prompts=@($prompts);generationOptions=$generationOptions;timeoutSeconds=300
    plannedPairs=$Modes.Count*$PromptCount*$PairsPerPrompt;plannedRequests=$Modes.Count*$PromptCount*(1+4*$PairsPerPrompt)
    results=[Collections.Generic.List[object]]::new();pairs=[Collections.Generic.List[object]]::new();summary=$null;runError=$null;cleanupError=$null;passed=$false
}
$client=$null; $ownsRuntime=$false; $captureRoot=$null
try {
    if ($Phase -eq 'Measurement' -and $report.gitDirty) { throw 'Commit the harness and use a clean Git revision for Measurement.' }
    $report.serverVersion=(Invoke-RestMethod "$ollama/api/version" -TimeoutSec 20).version
    if ($report.serverVersion -cne $ExpectedServerVersion) { throw 'Ollama version mismatch.' }
    $tags=Invoke-RestMethod "$ollama/api/tags" -TimeoutSec 20
    $matching=@($tags.models | Where-Object {$_.name -ceq $model})
    if ($matching.Count -ne 1 -or $matching[0].digest -cne $digest) { throw 'Model digest mismatch.' }
    $report.modelMetadata=$matching[0]
    Assert-Empty (Get-Runtime)
    $status=Get-RelayStatus
    if ($status.captureCount -ne 0 -or $status.active -or $null -ne $status.pendingCaptureIndex) { throw 'Start a fresh deferred relay before each run.' }
    $captureRoot=$status.captureDirectory; $report.captureRoot=$captureRoot
    $health=Invoke-RestMethod "$api/api/health" -TimeoutSec 20
    if ($health.service -cne 'AgenticAI.Api' -or $health.status -cne 'ok') { throw 'Unexpected API health response.' }
    $handler=[Net.Http.SocketsHttpHandler]::new()
    $handler.UseProxy=$false; $handler.AllowAutoRedirect=$false; $handler.ConnectTimeout=[TimeSpan]::FromSeconds(5); $handler.MaxResponseDrainSize=0
    $client=[Net.Http.HttpClient]::new($handler,$true); $client.Timeout=[Threading.Timeout]::InfiniteTimeSpan
    $group=0; $globalPair=0
    foreach ($mode in $Modes) {
        foreach ($prompt in $prompts) {
            Assert-Version
            $appPayload=$utf8.GetBytes((ConvertTo-Json -InputObject ([ordered]@{message=$prompt.text;options=$generationOptions}) -Depth 10 -Compress))
            $ownsRuntime=$true
            $reference=Invoke-Sample $mode $prompt 'Application' 'discovery' 0 $appPayload $null ($group -gt 0)
            $group++
            $replayPayload=[IO.File]::ReadAllBytes("$($reference.directory)/upstream/request.json")
            for ($pair=1; $pair -le $PairsPerPrompt; $pair++) {
                $order=if ($globalPair%2 -eq 0) { @('Application','Replay') } else { @('Replay','Application') }
                New-Pair $mode $prompt $pair $order $reference $appPayload $replayPayload
                $globalPair++
                Assert-Version
            }
        }
    }
    Assert-RelayIdle
    Assert-Version
    $finalHead=(& git -C $repoRoot rev-parse HEAD | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $finalHead -cne $head) { throw 'Git revision changed during the run.' }
    $finalStatus=@(& git -C $repoRoot status --porcelain)
    if ($LASTEXITCODE -ne 0 -or ($finalStatus -join "`n") -cne ($gitStatus -join "`n")) { throw 'Git status changed during the run.' }
    if ((Get-Hash $PSCommandPath) -cne $report.scriptSha256 -or (Get-Hash (Join-Path $PSScriptRoot 'OllamaBenchmarkRelay/Program.cs')) -cne $report.relaySourceSha256) { throw 'Harness or relay source changed during the run.' }
    $report.passed=($report.pairs.Count -eq $report.plannedPairs -and $report.results.Count -eq $report.plannedRequests)
    if (-not $report.passed) { throw 'Unexpected experiment cardinality.' }
}
catch { $report.runError=$_.Exception.Message; throw }
finally {
    if ($ownsRuntime) {
        try {
            # Do not unload while an upstream request is still in flight.
            for ($i=0; $i -lt 100; $i++) {
                $status=Get-RelayStatus
                if ($status.captureDirectory -cne $captureRoot) { throw 'Relay session changed during cleanup.' }
                if (-not $status.active) { break }
                Start-Sleep -Milliseconds 100
            }
            if ($status.active) { throw 'Relay is still active; preserve its capture and unload manually after it stops.' }
            if ($null -ne $status.pendingCaptureIndex) {
                $pendingIndex=$status.pendingCaptureIndex
                $null=Invoke-RestMethod "$relay/__benchmark/persist/$pendingIndex" -Method Post -TimeoutSec 30
            }
            Reset-P01
        } catch { $report.cleanupError=$_.Exception.Message; $report.passed=$false; Write-Warning $report.cleanupError }
    }
    if ($null -ne $client) { $client.Dispose() }
    $report.summary=[ordered]@{
        plannedRequests=$report.plannedRequests;recordedRequests=$report.results.Count
        validRequests=@($report.results | Where-Object {$_.measurementValid}).Count
        measuredRequests=@($report.results | Where-Object {$_.samplePhase -eq 'measurement'}).Count
        validMeasurements=@($report.results | Where-Object {$_.samplePhase -eq 'measurement' -and $_.measurementValid}).Count
        discoveryRequests=@($report.results | Where-Object {$_.samplePhase -eq 'discovery'}).Count
        warmupRequests=@($report.results | Where-Object {$_.samplePhase -eq 'warmup'}).Count
        plannedPairs=$report.plannedPairs;completedPairs=$report.pairs.Count
        comparablePairs=@($report.pairs | Where-Object {$_.comparable}).Count
        nonComparablePairs=@($report.pairs | Where-Object {-not $_.comparable}).Count
    }
    $report.completedAtUtc=[DateTimeOffset]::UtcNow.ToString('o')
    Save-Json $reportPath $report
    Write-Host "Report: $reportPath"
    $report.summary | Format-List
}
if (-not $report.passed) { throw 'Application benchmark failed; inspect report.json.' }
