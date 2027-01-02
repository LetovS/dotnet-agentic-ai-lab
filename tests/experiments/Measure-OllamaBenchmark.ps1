#requires -Version 7.4
<#
.SYNOPSIS
    Measure local Ollama inference with verified CPU-only residency.
.DESCRIPTION
    Sequential, direct /api/chat measurements. Saves request and response entity
    bytes, before/after runtime snapshots, chunk observation times, and a report.
    Cold means unloaded in Ollama, not a cold OS file cache.
    Mixed uses the first N matched prompts; Fixed repeats Q01. Repeated primes
    each measured prompt. WarmVaried uses a separate warmup and the mixed set.
    A valid response with no final text is retained as a budget/answer outcome.
#>
[CmdletBinding()]
param(
    [string]$BaseUrl = 'http://127.0.0.1:11434',
    [ValidateSet('P01', 'P02', 'P03')]
    [string[]]$Profiles = @('P01', 'P02', 'P03'),
    [ValidateSet('Buffered', 'Streaming')]
    [string]$Mode = 'Streaming',
    [ValidateSet('Cold', 'WarmVaried', 'Repeated')]
    [string]$Condition = 'Cold',
    [ValidateSet('Smoke', 'Pilot', 'Measurement')]
    [string]$Phase = 'Pilot',
    [ValidateSet('Fixed', 'Mixed')]
    [string]$PromptSet = 'Mixed',
    [ValidateRange(1, 5)]
    [int]$Repetitions = 3,
    [ValidateRange(1, 2048)]
    [int]$MaxOutputTokens = 256,
    [ValidateRange(1, 1800)]
    [int]$TimeoutSeconds = 300,
    [string]$ExpectedServerVersion = '0.40.3',
    [string]$OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$BaseUrl = $BaseUrl.TrimEnd('/')
$uri = [uri]$BaseUrl
if (-not $uri.IsLoopback -or $uri.Scheme -notin @('http', 'https')) {
    throw 'This harness is restricted to a loopback Ollama endpoint.'
}
if ($Profiles.Count -eq 0 -or @($Profiles | Select-Object -Unique).Count -ne $Profiles.Count) {
    throw 'Specify at least one profile, without duplicates.'
}
if ($Condition -eq 'WarmVaried' -and $PromptSet -ne 'Mixed') {
    throw 'WarmVaried requires the Mixed prompt set.'
}

$definitions = @{
    P01 = @{ model = 'qwen2.5:3b'; think = $null; digest = '357c53fb659c5076de1d65ccb0b397446227b71a42be9d1603d46168015c9e4b' }
    P02 = @{ model = 'qwen3.5:9b'; think = $false; digest = '56671c2ab9385f9cfcb404638e32cd62d88e3501d44822208363c010179a3c90' }
    P03 = @{ model = 'qwen3.5:9b'; think = $true; digest = '56671c2ab9385f9cfcb404638e32cd62d88e3501d44822208363c010179a3c90' }
}
$prompts = @(
    @{ id = 'Q01'; text = "Explain the difference between HTTP 502 and HTTP 503`nin exactly two short sentences."; expected = 'Two short sentences; distinguish invalid upstream response from temporary service unavailability.' }
    @{ id = 'Q02'; text = 'What is 17 multiplied by 23? Return only the integer.'; expected = '391 only.' }
    @{ id = 'Q03'; text = 'Context: Service Atlas allows two retries after the initial attempt. Service Cedar does not retry. Based only on this context, how many total attempts may Atlas make? Answer with one integer.'; expected = '3 only.' }
    @{ id = 'Q04'; text = 'Explain why a cancellation token should be passed to asynchronous I/O. Answer in exactly two concise bullet points.'; expected = 'Two points about cooperative cancellation and resource use.' }
    @{ id = 'Q05'; text = 'Return the following identifiers in alphabetical order, separated by commas and no other text: delta, alpha, gamma, beta.'; expected = 'alpha, beta, delta, gamma' }
)
$warmupPrompt = @{ id = 'W00'; text = 'Reply with a short greeting in English.'; expected = 'Short greeting.' }
$options = [ordered]@{
    num_ctx = 4096
    num_gpu = 0
    num_predict = $MaxOutputTokens
    temperature = 0
    top_p = 0.9
    top_k = 40
    seed = 42
    presence_penalty = 0
    frequency_penalty = 0
    repeat_penalty = 1.0
}
$utf8 = [System.Text.UTF8Encoding]::new($false, $true)
$maxResponseBytes = 8MB

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $suffix = [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $OutputDirectory = Join-Path ([System.IO.Path]::GetTempPath()) "ollama-benchmark-$stamp-$suffix"
}
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) {
    throw "Output directory already exists: $OutputDirectory"
}
$null = [System.IO.Directory]::CreateDirectory($OutputDirectory)
$reportPath = Join-Path $OutputDirectory 'report.json'

function Save-Json {
    param([string]$Path, $Value)
    $json = ConvertTo-Json -InputObject $Value -Depth 30
    [System.IO.File]::WriteAllText($Path, $json, $utf8)
}

function Get-RunningSnapshot {
    $snapshot = Invoke-RestMethod -Uri "$BaseUrl/api/ps" -TimeoutSec 20
    if ($null -eq $snapshot.PSObject.Properties['models']) {
        throw 'Missing models property in /api/ps.'
    }
    return $snapshot
}

function Assert-EmptyRuntime {
    param($Snapshot)
    if (@($Snapshot.models).Count -ne 0) {
        throw 'Expected no resident models. Unrelated models will not be unloaded.'
    }
}

function Assert-LoadedRuntime {
    param($Snapshot, $definition)
    $models = @($Snapshot.models)
    if ($models.Count -ne 1 -or $models[0].name -cne $definition.model) {
        throw "Expected only $($definition.model) to be resident."
    }
    $model = $models[0]
    if ($model.digest -cne $definition.digest) {
        throw 'Loaded model digest does not match the pinned digest.'
    }
    if ($null -eq $model.size_vram -or $model.size_vram -ne 0) {
        throw 'CPU-only execution was not confirmed.'
    }
    if ($model.context_length -ne $options.num_ctx -or $model.runner -cne 'llamacpp') {
        throw 'Unexpected runtime context length or runner.'
    }
    return $model
}

function Reset-SelectedModel {
    param($definition)
    $snapshot = Get-RunningSnapshot
    $models = @($snapshot.models)
    if ($models.Count -eq 0) { return }
    if ($models.Count -ne 1 -or $models[0].name -cne $definition.model) {
        throw 'Refusing to unload an unrelated or ambiguous resident model.'
    }
    $body = ConvertTo-Json -InputObject @{
        model = $definition.model
        keep_alive = 0
        stream = $false
    } -Compress
    $null = Invoke-RestMethod -Uri "$BaseUrl/api/generate" -Method Post `
        -ContentType 'application/json' -Body $body -TimeoutSec 30
    for ($i = 0; $i -lt 80; $i++) {
        $snapshot = Get-RunningSnapshot
        if (@($snapshot.models).Count -eq 0) { return }
        if (@($snapshot.models).Count -ne 1 -or $snapshot.models[0].name -cne $definition.model) {
            throw 'Unexpected model appeared during unload.'
        }
        Start-Sleep -Milliseconds 250
    }
    throw 'Model unload was not confirmed.'
}

function Add-ResponseObject {
    param(
        [string]$Json,
        [System.Collections.IDictionary]$Record,
        [System.Collections.IDictionary]$State,
        [bool]$Streaming,
        $ObservedMs
    )
    if ([string]::IsNullOrWhiteSpace($Json)) { return }
    if ($null -ne $State.terminal) { throw 'Response object after done=true.' }
    $data = ConvertFrom-Json -InputObject $Json -AsHashtable
    if ($data -isnot [System.Collections.IDictionary]) { throw 'Expected a JSON object.' }
    if ($data.Contains('error')) { throw "Provider error: $($data['error'])" }
    if ($data['model'] -cne $Record.model -or $data['done'] -isnot [bool]) {
        throw 'Unexpected model or missing boolean done flag.'
    }
    $content = ''
    $thinking = ''
    $message = $data['message']
    if ($null -ne $message) {
        if ($message -isnot [System.Collections.IDictionary]) { throw 'Invalid message object.' }
        if ($message['role'] -cne 'assistant') { throw 'Unexpected message role.' }
        foreach ($field in @('content', 'thinking')) {
            if ($null -ne $message[$field] -and $message[$field] -isnot [string]) {
                throw "Invalid message.$field value."
            }
        }
        $content = [string]$message['content']
        $thinking = [string]$message['thinking']
    }
    elseif (-not $data['done']) {
        throw 'Missing message in nonterminal response.'
    }
    $null = $State.content.Append($content)
    $null = $State.thinking.Append($thinking)
    if ($Streaming) {
        if (($content.Length -gt 0 -or $thinking.Length -gt 0) -and $null -eq $Record.firstGeneratedFragmentMs) {
            $Record.firstGeneratedFragmentMs = $ObservedMs
        }
        if ($thinking.Length -gt 0 -and $null -eq $Record.firstThinkingMs) {
            $Record.firstThinkingMs = $ObservedMs
        }
        if ($content.Length -gt 0 -and $null -eq $Record.firstContentMs) {
            $Record.firstContentMs = $ObservedMs
        }
        if (-not [string]::IsNullOrWhiteSpace($content) -and $null -eq $Record.firstNonWhitespaceContentMs) {
            $Record.firstNonWhitespaceContentMs = $ObservedMs
        }
        $State.chunks.Add([ordered]@{
            index = $State.chunks.Count + 1
            observedMs = $ObservedMs
            contentChars = $content.Length
            thinkingChars = $thinking.Length
            done = $data['done']
        })
        if ($data['done']) { $Record.terminalMs = $ObservedMs }
    }
    if ($data['done']) { $State.terminal = $data }
}

function Set-NativeMetrics {
    param([System.Collections.IDictionary]$Record, [System.Collections.IDictionary]$Terminal)
    $metrics = [ordered]@{}
    foreach ($field in @('total_duration', 'load_duration', 'prompt_eval_count', 'prompt_eval_duration', 'eval_count', 'eval_duration', 'prompt_eval_cached_count')) {
        $value = $Terminal[$field]
        if ($field -eq 'prompt_eval_cached_count' -and $null -eq $value) {
            $metrics[$field] = $null
            continue
        }
        if (($value -isnot [int] -and $value -isnot [long]) -or $value -lt 0) {
            throw "Missing or invalid native metric: $field"
        }
        $metrics[$field] = [long]$value
    }
    if ($Terminal['done_reason'] -isnot [string] -or [string]::IsNullOrWhiteSpace($Terminal['done_reason'])) {
        throw 'Missing done_reason.'
    }
    $Record.doneReason = $Terminal['done_reason']
    $Record.native = $metrics
    $Record.nativeTotalMs = $metrics.total_duration / 1e6
    if ($metrics.eval_duration -gt 0) {
        $Record.decodeTokensPerSecond = $metrics.eval_count * 1e9 / $metrics.eval_duration
    }
    if ($metrics.prompt_eval_duration -gt 0 -and $null -ne $metrics.prompt_eval_cached_count -and $metrics.prompt_eval_cached_count -le $metrics.prompt_eval_count) {
        $Record.uncachedPromptTokensPerSecond = ($metrics.prompt_eval_count - $metrics.prompt_eval_cached_count) * 1e9 / $metrics.prompt_eval_duration
    }
    $Record.metricsValid = $true
}

function Invoke-NativeMeasurement {
    param(
        [System.Net.Http.HttpClient]$Client,
        [string]$ProfileId,
        $Prompt,
        [string]$SamplePhase,
        [int]$Index,
        [int]$Repetition,
        [bool]$ExpectResident
    )
    $definition = $definitions[$ProfileId]
    $sampleName = '{0:D4}-{1}-{2}-{3}' -f $Index, $ProfileId, $SamplePhase, $Prompt.id
    $relative = "samples/$sampleName"
    $sampleDir = Join-Path $OutputDirectory $relative
    $null = [System.IO.Directory]::CreateDirectory($sampleDir)
    $record = [ordered]@{
        index = $Index; profile = $ProfileId; model = $definition.model; promptId = $Prompt.id
        samplePhase = $SamplePhase; repetition = $Repetition; mode = $Mode; condition = $Condition
        thinkingRequested = $definition.think; expectResident = $ExpectResident; sampleDirectory = $relative
        startedAtUtc = $null; requestAttempted = $false; statusCode = $null; contentType = $null
        headersMs = $null; firstGeneratedFragmentMs = $null; firstThinkingMs = $null
        firstContentMs = $null; firstNonWhitespaceContentMs = $null; terminalMs = $null; totalMs = $null
        bodyReadComplete = $false; transportSuccess = $false; protocolComplete = $false
        metricsValid = $false; environmentValid = $false; measurementValid = $false
        timedOut = $false; doneReason = $null; native = $null; nativeTotalMs = $null
        decodeTokensPerSecond = $null; uncachedPromptTokensPerSecond = $null
        contentChars = 0; thinkingChars = 0; thinkingObserved = $false; profileOutputConsistent = $false
        finalTextPresent = $false; answerOutcome = 'not-evaluated'
        runtimeSizeBytes = $null; runtimeVramBytes = $null; runtimeContext = $null; runtimeDigest = $null
        requestSha256 = $null; responseSha256 = $null; error = $null; environmentError = $null
    }
    $state = [ordered]@{
        terminal = $null
        content = [System.Text.StringBuilder]::new()
        thinking = [System.Text.StringBuilder]::new()
        chunks = [System.Collections.Generic.List[object]]::new()
    }
    $request = $null
    $response = $null
    $responseStream = $null
    $cts = $null
    $watch = [System.Diagnostics.Stopwatch]::new()
    $raw = [System.IO.MemoryStream]::new()
    $line = [System.IO.MemoryStream]::new()
    $rawName = if ($Mode -eq 'Streaming') { 'response.ndjson' } else { 'response.json' }
    try {
        $before = Get-RunningSnapshot
        Save-Json (Join-Path $sampleDir 'runtime-before.json') $before
        if ($ExpectResident) { $null = Assert-LoadedRuntime $before $definition }
        else { Assert-EmptyRuntime $before }

        $payload = [ordered]@{
            model = $definition.model
            stream = ($Mode -eq 'Streaming')
            keep_alive = '10m'
            messages = @(@{ role = 'user'; content = $Prompt.text })
            options = $options
        }
        if ($null -ne $definition.think) { $payload.think = $definition.think }
        $requestBytes = $utf8.GetBytes((ConvertTo-Json -InputObject $payload -Depth 10 -Compress))
        $requestPath = Join-Path $sampleDir 'request.json'
        [System.IO.File]::WriteAllBytes($requestPath, $requestBytes)
        $record.requestSha256 = (Get-FileHash -LiteralPath $requestPath -Algorithm SHA256).Hash
        $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post, [uri]"$BaseUrl/api/chat")
        $request.Content = [System.Net.Http.ByteArrayContent]::new($requestBytes)
        $request.Content.Headers.ContentType = [System.Net.Http.Headers.MediaTypeHeaderValue]::new('application/json')
        $cts = [System.Threading.CancellationTokenSource]::new()
        $cts.CancelAfter([TimeSpan]::FromSeconds($TimeoutSeconds))
        $token = $cts.Token
        $record.startedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        $record.requestAttempted = $true
        $watch.Start()
        $response = $Client.SendAsync($request, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead, $token).GetAwaiter().GetResult()
        $record.headersMs = [Math]::Round($watch.Elapsed.TotalMilliseconds, 3)
        $record.statusCode = [int]$response.StatusCode
        $record.contentType = [string]$response.Content.Headers.ContentType
        $responseStream = $response.Content.ReadAsStreamAsync($token).GetAwaiter().GetResult()
        $buffer = [byte[]]::new(8192)
        $parseStreaming = ($Mode -eq 'Streaming' -and $record.statusCode -eq 200)
        while ($true) {
            $read = $responseStream.ReadAsync($buffer, 0, $buffer.Length, $token).GetAwaiter().GetResult()
            $observedMs = [Math]::Round($watch.Elapsed.TotalMilliseconds, 3)
            if ($read -eq 0) { break }
            if ($raw.Length + $read -gt $maxResponseBytes) { throw 'Response exceeds the 8 MiB harness safety limit.' }
            $raw.Write($buffer, 0, $read)
            if ($parseStreaming) {
                # Preserve raw entity bytes; timestamp complete NDJSON records at
                # the read that supplied their final byte, not as model tokens.
                $offset = 0
                while ($offset -lt $read) {
                    $lf = [Array]::IndexOf[byte]($buffer, [byte]10, $offset, ($read - $offset))
                    if ($lf -lt 0) {
                        $line.Write($buffer, $offset, $read - $offset)
                        break
                    }
                    $line.Write($buffer, $offset, $lf - $offset)
                    Add-ResponseObject ($utf8.GetString($line.ToArray())) $record $state $true $observedMs
                    $line.SetLength(0)
                    $line.Position = 0
                    $offset = $lf + 1
                }
            }
        }
        $watch.Stop()
        $record.bodyReadComplete = $true
        $record.transportSuccess = ($record.statusCode -eq 200)
        if (-not $record.transportSuccess) { throw "Unexpected HTTP status $($record.statusCode)." }
        if ($parseStreaming) {
            if ($line.Length -gt 0) {
                # EOF completes a final non-newline-terminated record, if valid.
                Add-ResponseObject ($utf8.GetString($line.ToArray())) $record $state $true $observedMs
            }
        }
        else {
            Add-ResponseObject ($utf8.GetString($raw.ToArray())) $record $state $false $null
        }
        if ($null -eq $state.terminal) { throw 'Response ended without done=true.' }
        $record.protocolComplete = $true
        $record.doneReason = $state.terminal['done_reason']
        Set-NativeMetrics $record $state.terminal
    }
    catch {
        $record.error = $_.Exception.Message
        if ($null -ne $cts) { $record.timedOut = $cts.IsCancellationRequested }
    }
    finally {
        $watch.Stop()
        if ($record.requestAttempted) { $record.totalMs = [Math]::Round($watch.Elapsed.TotalMilliseconds, 3) }
        if ($null -ne $responseStream) { $responseStream.Dispose() }
        if ($null -ne $response) { $response.Dispose() }
        if ($null -ne $request) { $request.Dispose() }
        if ($null -ne $cts) { $cts.Dispose() }
        $responsePath = Join-Path $sampleDir $rawName
        [System.IO.File]::WriteAllBytes($responsePath, $raw.ToArray())
        $record.responseSha256 = (Get-FileHash -LiteralPath $responsePath -Algorithm SHA256).Hash
        $raw.Dispose()
        $line.Dispose()
    }

    $answer = $state.content.ToString()
    $thought = $state.thinking.ToString()
    $record.contentChars = $answer.Length
    $record.thinkingChars = $thought.Length
    $record.thinkingObserved = ($thought.Length -gt 0)
    # P01/P02 do not expect an observable thinking field. P03 may exhaust
    # its budget or emit no such field; keep that observation separate.
    $record.profileOutputConsistent = ($ProfileId -eq 'P03' -or -not $record.thinkingObserved)
    $record.finalTextPresent = -not [string]::IsNullOrWhiteSpace($answer)
    if ($record.protocolComplete) {
        if ($record.doneReason -eq 'length') {
            $record.answerOutcome = if ($record.finalTextPresent) { 'length-with-text' } else { 'length-without-final-text' }
        }
        elseif ($record.doneReason -eq 'stop') {
            $record.answerOutcome = if ($record.finalTextPresent) { 'stop-with-text' } else { 'stop-without-final-text' }
        }
        else { $record.answerOutcome = 'other-finish-reason' }
    }
    Save-Json (Join-Path $sampleDir 'decoded.json') ([ordered]@{ content = $answer; thinking = $thought; chunks = @($state.chunks.ToArray()) })
    if ($record.requestAttempted) {
        try {
            $after = Get-RunningSnapshot
            Save-Json (Join-Path $sampleDir 'runtime-after.json') $after
            $loaded = Assert-LoadedRuntime $after $definition
            $record.runtimeSizeBytes = $loaded.size
            $record.runtimeVramBytes = $loaded.size_vram
            $record.runtimeContext = $loaded.context_length
            $record.runtimeDigest = $loaded.digest
            $record.environmentValid = $true
        }
        catch { $record.environmentError = $_.Exception.Message }
    }
    $record.measurementValid = $record.transportSuccess -and $record.protocolComplete -and $record.metricsValid -and $record.environmentValid -and $record.profileOutputConsistent
    Save-Json (Join-Path $sampleDir 'measurement.json') $record
    return [pscustomobject]$record
}

function Save-Report {
    $all = @($report.results.ToArray())
    $measured = @($all | Where-Object { $_.samplePhase -eq 'measurement' })
    $valid = @($measured | Where-Object { $_.measurementValid })
    $report.summary = [ordered]@{
        plannedMeasurements = $Profiles.Count * $Repetitions
        recordedMeasurements = $measured.Count
        attemptedMeasurements = @($measured | Where-Object { $_.requestAttempted }).Count
        validMeasurements = $valid.Count
        invalidMeasurements = $measured.Count - $valid.Count
        warmupOrPrimeRecords = $all.Count - $measured.Count
        validWithFinalText = @($valid | Where-Object { $_.finalTextPresent }).Count
        validWithoutFinalText = @($valid | Where-Object { -not $_.finalTextPresent }).Count
        lengthWithoutFinalText = @($valid | Where-Object { $_.answerOutcome -eq 'length-without-final-text' }).Count
    }
    # Serialize a plain array explicitly rather than relying on List serialization.
    $snapshot = [ordered]@{}
    foreach ($key in $report.Keys) { $snapshot[$key] = $report[$key] }
    $snapshot.results = $all
    Save-Json $reportPath $snapshot
}

function Invoke-AndRecord {
    param([string]$ProfileId, $Prompt, [string]$SamplePhase, [int]$Repetition, [bool]$ExpectResident)
    $item = Invoke-NativeMeasurement $client $ProfileId $Prompt $SamplePhase ($report.results.Count + 1) $Repetition $ExpectResident
    $report.results.Add($item)
    Save-Report
    Write-Host ('{0} {1} {2} {3}: total={4} ms; decode={5}; TTFC={6}; outcome={7}; valid={8}' -f `
        $ProfileId, $SamplePhase, $Prompt.id, $Condition, $item.totalMs, $item.decodeTokensPerSecond, $item.firstContentMs, $item.answerOutcome, $item.measurementValid)
    if (-not $item.measurementValid) {
        throw "Invalid measurement; see $($item.sampleDirectory)/measurement.json. No automatic retry."
    }
}

$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$gitHead = (& git -C $repoRoot rev-parse HEAD | Out-String).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot determine Git revision.' }
$gitStatus = @(& git -C $repoRoot status --porcelain)
if ($LASTEXITCODE -ne 0) { throw 'Cannot determine Git working tree status.' }
$report = [ordered]@{
    schemaVersion = 1; kind = 'native-ollama-benchmark'; phase = $Phase
    recordedAtUtc = [DateTimeOffset]::UtcNow.ToString('o'); completedAtUtc = $null
    gitCommit = $gitHead; gitDirty = ($gitStatus.Count -gt 0)
    scriptSha256 = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
    powerShellVersion = $PSVersionTable.PSVersion.ToString(); os = [System.Runtime.InteropServices.RuntimeInformation]::OSDescription
    cpu = $null; physicalMemoryBytes = $null; logicalProcessors = [Environment]::ProcessorCount
    providerEndpoint = $BaseUrl; expectedServerVersion = $ExpectedServerVersion; serverVersion = $null
    profiles = @($Profiles | ForEach-Object { [ordered]@{ id = $_; model = $definitions[$_].model; digest = $definitions[$_].digest; think = $definitions[$_].think } })
    mode = $Mode; condition = $Condition; promptSet = $PromptSet; repetitions = $Repetitions
    timeoutSeconds = $TimeoutSeconds; keepAlive = '10m'; options = $options
    prompts = $prompts; warmupPrompt = $warmupPrompt; modelMetadata = @()
    results = [System.Collections.Generic.List[object]]::new(); summary = $null; runError = $null; cleanupError = $null
}
$client = $null
$activeProfile = $null
try {
    if ($IsWindows -and (Get-Command Get-CimInstance -ErrorAction SilentlyContinue)) {
        try {
            $report.cpu = @((Get-CimInstance Win32_Processor).Name)
            $report.physicalMemoryBytes = (Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory
        }
        catch { Write-Warning 'Hardware inventory unavailable; record it manually.' }
    }
    $report.serverVersion = (Invoke-RestMethod -Uri "$BaseUrl/api/version" -TimeoutSec 20).version
    if ($report.serverVersion -cne $ExpectedServerVersion) { throw 'Unexpected Ollama server version.' }
    Assert-EmptyRuntime (Get-RunningSnapshot)
    $tags = Invoke-RestMethod -Uri "$BaseUrl/api/tags" -TimeoutSec 20
    foreach ($id in $Profiles) {
        $definition = $definitions[$id]
        $matched = @($tags.models | Where-Object { $_.name -ceq $definition.model })
        if ($matched.Count -ne 1 -or $matched[0].digest -cne $definition.digest) {
            throw "Missing or changed model digest: $($definition.model)"
        }
        $report.modelMetadata += [ordered]@{ profile = $id; model = $definition.model; digest = $matched[0].digest; size = $matched[0].size; details = $matched[0].details }
    }
    $handler = [System.Net.Http.SocketsHttpHandler]::new()
    $handler.UseProxy = $false
    $handler.AllowAutoRedirect = $false
    $handler.ConnectTimeout = [TimeSpan]::FromSeconds(5)
    $handler.MaxResponseDrainSize = 0
    $client = [System.Net.Http.HttpClient]::new($handler, $true)
    $client.Timeout = [System.Threading.Timeout]::InfiniteTimeSpan
    Save-Report

    foreach ($id in $Profiles) {
        Assert-EmptyRuntime (Get-RunningSnapshot)
        $activeProfile = $definitions[$id]
        if ($Condition -eq 'WarmVaried') {
            Invoke-AndRecord $id $warmupPrompt 'warmup' 0 $false
        }
        for ($rep = 1; $rep -le $Repetitions; $rep++) {
            $prompt = if ($PromptSet -eq 'Fixed') { $prompts[0] } else { $prompts[$rep - 1] }
            switch ($Condition) {
                'Cold' {
                    Invoke-AndRecord $id $prompt 'measurement' $rep $false
                    Reset-SelectedModel $activeProfile
                }
                'WarmVaried' {
                    Invoke-AndRecord $id $prompt 'measurement' $rep $true
                }
                'Repeated' {
                    Invoke-AndRecord $id $prompt 'prime' $rep ($rep -gt 1)
                    Invoke-AndRecord $id $prompt 'measurement' $rep $true
                }
            }
        }
        Reset-SelectedModel $activeProfile
        $activeProfile = $null
    }
}
catch {
    $report.runError = $_.Exception.Message
    throw
}
finally {
    if ($null -ne $activeProfile) {
        try { Reset-SelectedModel $activeProfile }
        catch { $report.cleanupError = $_.Exception.Message; Write-Warning $report.cleanupError }
    }
    if ($null -ne $client) { $client.Dispose() }
    $report.completedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
    Save-Report
    Write-Host "Report: $reportPath"
}

[pscustomobject]$report.summary | Format-List
