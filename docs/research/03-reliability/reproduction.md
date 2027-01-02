# Research 03 — Reproduction Guide

[Русская версия](reproduction.ru.md) · [Research report](README.md) · [Original evidence](evidence/manifest.json)

**Roadmap:** 01.6 — Reliability  
**Scope:** Reproduce the 01.6.9 fault injection experiments with the final harness.

## 1. Prerequisites and scope

The goal is to reproduce observable contracts, not exact historical latency, timestamps, trace IDs or hashes. The original study recorded 14 reports and 49 passing measurements. A passing negative experiment means a correctly handled failure, not necessarily HTTP 200.

Use a repository revision containing the completed 01.6.9 tools. The historical application revision `ca2e53165a8c9a5901d7ab3d5abfac632cc7f71f` predates the harness commit; do not check it out expecting the final harness to exist there.

- Windows, PowerShell 7.4+, Git and `curl.exe` (historical PowerShell 7.6.11).
- .NET 9 runtime/targeting support and a compatible SDK. Follow `global.json` and `.github/workflows/ci.yml`. The native Microsoft.Testing.Platform CLI below uses the .NET 10 SDK; the application and fault server target .NET 9.
- Ollama with `qwen2.5:3b` installed (historical runtime 0.40.3, model ID `357c53fb659c`). Run `ollama pull qwen2.5:3b` if missing.
- Local ports 5006, 11434, 11435; no unrelated requests during experiments.

Historical hardware: Ryzen 5 5600, 32 GB RAM, CPU inference, context 4096. Record environment differences. Use an isolated local instance: stopping Ollama and unloading a model disrupt other callers. Never run these experiments against shared or production services. `Production` below is the ASP.NET Core environment name for local testing.

Run commands from the repository root in PowerShell 7. Start Ollama with its local configuration, ensuring port 11434 is accessible on loopback; check for an existing listener before starting another instance.

```powershell
$PSVersionTable.PSVersion
dotnet --info
git rev-parse HEAD
git status --short
ollama --version
ollama list
ollama ps
curl.exe --version
Test-NetConnection 127.0.0.1 -Port 11434
```

## 2. Build and automated regression

Stop existing experimental application processes before rebuilding.

```powershell
dotnet restore AgenticAI.sln
if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
dotnet build AgenticAI.sln --configuration Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
dotnet test --solution AgenticAI.sln --configuration Release --no-build --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Regression failed.' }
```

Historical checkpoint: 345 passing tests. Later revisions may contain additional tests. To reproduce the three repeated runs of the reliability regression class:

```powershell
1..3 | ForEach-Object {
    dotnet test --solution AgenticAI.sln --configuration Release --no-build --no-restore `
        --filter-class 'AgenticAI.Api.Tests.Integration.ReliabilityApiRegressionTests'
    if ($LASTEXITCODE -ne 0) { throw 'Reliability regression failed.' }
}
```

The historical class had 28 cases per run (84 executions over three runs). Expected negative cases can emit `fail:` logs even when tests pass; evaluate test results and exit code. The OllamaSharp 5.5.0 → 5.5.3 RED/GREEN dependency regression is documented in the report. This procedure uses the pinned dependency versions; it does not downgrade them.

## 3. Terminal setup

Use three dedicated terminals from the repository root: terminal 1 for the API, terminal 2 for measurements, terminal 3 for the fault server.

### Terminal 1 — API launcher

Define the helper once. Each call runs in the foreground. Stop the previous API with Ctrl+C before starting another configuration unless explicitly instructed to keep the same process.

```powershell
function Start-LabApi {
    param(
        [string]$ProviderEndpoint = 'http://127.0.0.1:11434',
        [string]$Model = 'qwen2.5:3b',
        [int]$RequestTimeout = 180,
        [int]$ConnectTimeout = 5,
        [int]$MaxRetries = 1
    )

    $env:ASPNETCORE_ENVIRONMENT = 'Production'
    $env:DOTNET_ENVIRONMENT = 'Production'
    $env:AI__Ollama__Endpoint = $ProviderEndpoint
    $env:AI__Ollama__Model = $Model
    $env:AI__Ollama__ContextLength = '4096'
    $env:AI__Reliability__RequestTimeoutSeconds = [string]$RequestTimeout
    $env:AI__Reliability__ConnectTimeoutSeconds = [string]$ConnectTimeout
    $env:AI__Reliability__MaxRetries = [string]$MaxRetries
    $env:AI__Reliability__RetryDelayMilliseconds = '250'

    dotnet run --project src/AgenticAI.Api --configuration Release `
        --no-launch-profile -- --urls http://127.0.0.1:5006
}
```

Harness arguments such as `-MaxRetries`, `-RequestTimeoutSeconds`, `-Model` and `-ProviderEndpoint` describe the expected configuration; they do not reconfigure a running API. The helper sets the actual application configuration. Keep them synchronized.

### Terminal 2 — output directory

```powershell
$runDir = Join-Path $env:TEMP ('agentic-ai-reliability-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runDir -ErrorAction Stop | Out-Null
Write-Host "New reports: $runDir"
```

Keep this terminal open throughout the series. All 14 new reports are written here, never into `docs/research/03-reliability/evidence`. After each API start, check readiness before sending requests:

```powershell
Test-NetConnection 127.0.0.1 -Port 5006
Get-NetTCPConnection -LocalPort 5006 -State Listen |
    Select-Object LocalAddress, LocalPort, OwningProcess
```

### Terminal 3 — controlled HTTP server

Start before EXP-04. It may remain running during real-provider experiments because ports differ.

```powershell
dotnet run --project tests/experiments/OllamaFaultServer --configuration Release `
    --no-launch-profile -- --urls http://127.0.0.1:11435
```

Check from terminal 2:

```powershell
Test-NetConnection 127.0.0.1 -Port 11435
Invoke-RestMethod -Uri 'http://127.0.0.1:11435/__fault/stats'
```

The server supports `/__fault/reset` and `/__fault/stats`. It is a sequential research tool, not an authenticated or concurrent production fault injection service. Bind only to loopback.

## 4. Baseline, provider outage and recovery (reports 01–03)

Start real Ollama. In terminal 1 run `Start-LabApi` with defaults. Terminal 2:

```powershell
ollama ps
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario baseline `
    -ReportPath (Join-Path $runDir '01-baseline.json')
$apiPidBefore = @(Get-NetTCPConnection -LocalPort 5006 -State Listen |
    Select-Object -ExpandProperty OwningProcess -Unique)
ollama ps
```

Expected: four HTTP 200 responses, nonempty text and `completed` on both streams. Record whether the model was already loaded; the first request can be slower because of initialization and model loading.

**EXP-01:** stop only Ollama (Quit from its tray icon, or Ctrl+C in its dedicated `ollama serve` terminal). Do not restart the API. Confirm TCP 11434 fails and TCP 5006 succeeds, then run in terminal 2:

```powershell
Test-NetConnection 127.0.0.1 -Port 11434
Test-NetConnection 127.0.0.1 -Port 5006
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario provider-unavailable `
    -ReportPath (Join-Path $runDir '02-provider-unavailable.json')
```

Expected: four HTTP 503 ProblemDetails responses with `provider_unavailable`. The real-provider harness does not count transport attempts.

**EXP-09 (outage recovery):** restart Ollama with the same configuration. Keep the API running. Terminal 2:

```powershell
Test-NetConnection 127.0.0.1 -Port 11434
$apiPidAfter = @(Get-NetTCPConnection -LocalPort 5006 -State Listen |
    Select-Object -ExpandProperty OwningProcess -Unique)
if ($apiPidBefore.Count -ne 1 -or $apiPidAfter.Count -ne 1 -or
    $apiPidBefore[0] -ne $apiPidAfter[0]) { throw 'API process changed.' }
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario recovery `
    -ReportPath (Join-Path $runDir '03-recovery-outage.json')
```

Expected: four HTTP 200 responses with the same API process ID. Retain console observations of port availability and PID separately from the JSON reports.

## 5. Missing model and timeout before delta (reports 04–05)

**EXP-02:** keep Ollama running, stop the API and start in terminal 1:

```powershell
Start-LabApi -Model 'reliability-missing-model:latest'
```

Check both listeners and confirm the model is absent; do not pull it. Terminal 2:

```powershell
ollama list
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario model-unavailable `
    -Model 'reliability-missing-model:latest' `
    -ReportPath (Join-Path $runDir '04-model-unavailable.json')
```

Expected: four HTTP 503 responses with `model_unavailable`.

**EXP-03:** stop the API and start with the original model and one-second deadline in terminal 1:

```powershell
Start-LabApi -RequestTimeout 1 -ConnectTimeout 1
```

Terminal 2:

```powershell
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario timeout-before-first-delta `
    -RequestTimeoutSeconds 1 `
    -ReportPath (Join-Path $runDir '05-timeout-before-first-delta.json')
```

The harness unloads the model and checks `/api/ps` before each request, outside the measured interval. Expected: four HTTP 504 ProblemDetails responses with `provider_timeout`.

This real-model test is timing-dependent. Faster hardware may start streaming before the deadline (HTTP 200 then SSE `error`) or complete successfully. Preserve the observed report and distinguish those outcomes from the expected pre-delta timeout. Do not rewrite evidence to force a pass. Controlled stalled-body regression tests provide deterministic timeout coverage. A client-observed duration slightly over one second does not by itself indicate a defective cooperative deadline.

## 6. Controlled timeout and cancellation (reports 06–07)

Ensure the final fault server is running. **EXP-04:** stop the API and start in terminal 1:

```powershell
Start-LabApi -ProviderEndpoint 'http://127.0.0.1:11435' `
    -RequestTimeout 3 -ConnectTimeout 1
```

Terminal 2:

```powershell
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario timeout-after-first-delta `
    -RequestTimeoutSeconds 3 -MaxRetries 1 `
    -ReportPath (Join-Path $runDir '06-timeout-after-first-delta.json')
```

Expected: both streaming endpoints return HTTP 200, exactly `delta` → `error` with `provider_timeout`, one provider call each and no `completed`. The server sends `Partial response`, then stalls for 10 s. Verify two cancellation messages in the fault server console (one per request).

**EXP-05a:** stop the API and start with a 180 s deadline in terminal 1:

```powershell
Start-LabApi -ProviderEndpoint 'http://127.0.0.1:11435' `
    -RequestTimeout 180 -ConnectTimeout 1
```

Explicitly reset the fault mode: the standalone cancellation script does not reset or select fault modes itself. Terminal 2:

```powershell
Invoke-RestMethod -Uri 'http://127.0.0.1:11435/__fault/reset' `
    -Method Post -ContentType 'application/json' `
    -Body (@{ mode = 'timeout-after-first-delta' } | ConvertTo-Json -Compress)
.\tests\experiments\Measure-ChatCancellation.ps1 `
    -ReportPath (Join-Path $runDir '07-client-cancellation.json')
Invoke-RestMethod -Uri 'http://127.0.0.1:11435/__fault/stats'
```

Expected: four passing client cancellation observations (`callerCancelled=true`, `guardCancelled=false`, `cancellationObserved=true`). Buffered calls cancel while waiting for headers (1000 ms); streaming calls receive HTTP 200 and `Partial response`, then cancel after 250 ms. Verify four new cancellations in the fault server log and four attempts in its current run. The API should not classify caller cancellation as `provider_timeout`. A deepest `SocketException` is compatible with cancellation if the harness also detects `OperationCanceledException` and caller cancellation.

Server logs are separate evidence of cancellation reaching a remote HTTP dependency. They do not prove that inference inside real Ollama stopped.

## 7. Real Ollama cancellation and recovery (reports 08–10)

Stop the API and run `Start-LabApi` with defaults in terminal 1. Warm up in terminal 2:

```powershell
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario baseline `
    -ReportPath (Join-Path $runDir '08-baseline-warmup.json')
ollama ps
```

Expected: four HTTP 200 responses and model context 4096. Verify CPU mode if reproducing the original configuration.

**EXP-05b:** run the following block as a whole in terminal 2 (or save it as a temporary `.ps1`). It creates the request and raw SSE capture in a separate subdirectory. The curl deadline is three seconds; the API deadline remains 180 s.

```powershell
& {
    $ErrorActionPreference = 'Stop'
    $PSNativeCommandUseErrorActionPreference = $false
    $rawDir = Join-Path $runDir 'curl'
    New-Item -ItemType Directory -Path $rawDir -Force | Out-Null
    $requestPath = Join-Path $rawDir 'request.json'
    $responsePath = Join-Path $rawDir 'response.sse'
    $reportPath = Join-Path $runDir '09-client-cancellation-real.json'
    if ((Test-Path $requestPath) -or (Test-Path $responsePath) -or (Test-Path $reportPath)) {
        throw 'Use a fresh output directory for a new cancellation run.'
    }
    $payload = @{
        message = 'List integers from 1 to 200, one per line. Do not stop early.'
        options = @{ temperature = 0; topP = 0.9; maxOutputTokens = 256; seed = 42 }
    }
    $payload | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $requestPath -Encoding utf8NoBOM
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $httpStatus = curl.exe --silent --show-error --no-buffer --max-time 3 `
        --request POST --header 'Content-Type: application/json' `
        --header 'Accept: text/event-stream' --data-binary "@$requestPath" `
        --output "$responsePath" --write-out '%{http_code}' `
        'http://127.0.0.1:5006/api/chat/stream'
    $curlExitCode = $LASTEXITCODE
    $watch.Stop()
    $body = if (Test-Path -LiteralPath $responsePath) {
        [string](Get-Content -LiteralPath $responsePath -Raw)
    } else {
        ''
    }
    $deltaCount = [regex]::Matches($body, '(?m)^event: delta\r?\ndata: [^\r\n]+\r?\n\r?\n').Count
    $hasTerminal = $body -match '(?m)^event: (completed|error)\r?$'
    $status = [int]$httpStatus
    $passed = $curlExitCode -eq 28 -and $status -eq 200 -and
        $deltaCount -gt 0 -and -not $hasTerminal
    $report = [ordered]@{
        scenario = 'client-cancellation-real-ollama'
        providerKind = 'real-ollama'
        model = 'qwen2.5:3b'
        gitCommit = (git rev-parse HEAD)
        recordedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        requestTimeoutSeconds = 180
        clientTimeoutSeconds = 3
        request = $payload
        statusCode = $status
        curlExitCode = $curlExitCode
        deltaCount = $deltaCount
        hasTerminalEvent = $hasTerminal
        totalMs = [Math]::Round($watch.Elapsed.TotalMilliseconds, 3)
        body = $body
        passed = $passed
    }
    $report | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $reportPath -Encoding utf8
    [pscustomobject]$report | Select-Object statusCode, curlExitCode, deltaCount, hasTerminalEvent, totalMs, passed
    Write-Host "Report: $reportPath"
}
```

Expected: curl code 28 (client deadline exceeded), HTTP 200, at least one complete delta frame, and no terminal event. The historical run captured 49 complete delta frames; this is not an acceptance threshold. If generation finishes before cancellation or no delta arrives, preserve the result as inconclusive for this specific experiment. Exact inference cancellation time cannot be inferred.

**EXP-09 (post-cancellation recovery):** do not restart either service. Terminal 2:

```powershell
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario recovery `
    -ReportPath (Join-Path $runDir '10-recovery-cancellation.json')
```

Expected: four HTTP 200 responses. This confirms subsequent service availability, not instantaneous termination of the cancelled inference.

## 8. Invalid responses and bounded retry (reports 11–14)

Stop the API and start in terminal 1:

```powershell
Start-LabApi -ProviderEndpoint 'http://127.0.0.1:11435' -MaxRetries 2
```

Configuration: 180 s deadline, 5 s connect timeout, 250 ms retry delay, and two retries (three buffered attempts including the initial call). No restart is required between the four following scenarios. The final reliability harness resets the fault mode for each endpoint, verifies run identity and compares attempt counts and retry request bodies. Terminal 2:

```powershell
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario invalid-response-before-delta `
    -MaxRetries 2 -ReportPath (Join-Path $runDir '11-invalid-before-delta.json')
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario invalid-response-after-delta `
    -MaxRetries 2 -ReportPath (Join-Path $runDir '12-invalid-after-delta.json')
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario retry-recovery `
    -MaxRetries 2 -ReportPath (Join-Path $runDir '13-retry-recovery.json')
.\tests\experiments\Measure-ChatReliability.ps1 -Scenario retry-exhaustion `
    -MaxRetries 2 -ReportPath (Join-Path $runDir '14-retry-exhaustion.json')
```

| Scenario | Buffered (per endpoint) | Streaming (per endpoint) | API / provider calls |
|---|---|---|---:|
| EXP-06a: invalid before delta | 502, invalid_provider_response, 1 attempt | Same | 4 / 4 |
| EXP-06b: invalid after delta | Not measured | 200, delta → error, invalid_provider_response, 1 attempt | 2 / 2 |
| EXP-07: retry recovery | 200, Recovery response, 2 attempts | 503, provider_overloaded, 1 attempt | 4 / 6 |
| EXP-08: retry exhaustion | 503, provider_overloaded, 3 attempts | 503, provider_overloaded, 1 attempt | 4 / 8 |
| Total | | | 14 / 20 |

For all four buffered measurements with retries, `sameRequestBody` must be true. The injected marker `FAULT_TEST_PRIVATE_DETAIL` must not appear in client responses. Attempt counts are measured by the provider, not inferred from latency. Identical request bodies alone do not prove idempotency.

## 9. Evidence integrity and run summary

Verify the historical manifest without changing it:

```powershell
$evidence = 'docs/research/03-reliability/evidence'
$manifest = Get-Content -LiteralPath (Join-Path $evidence 'manifest.json') -Raw | ConvertFrom-Json
foreach ($entry in $manifest.reports) {
    $path = Join-Path $evidence $entry.file
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256 -ErrorAction Stop).Hash
    if ($hash -ne $entry.sha256) { throw "Evidence hash mismatch: $($entry.file)" }
}
$manifest | Select-Object reportCount, measurementCount, passed, failed
```

Expected historical totals: 14 reports, 49 measurements, 49 passed, 0 failed. SHA256 is a byte-level comparison. Checkout line-ending conversion or reserialization can change hashes; investigate any mismatch rather than updating the manifest to hide it.

Summarize new reports in `$runDir`. The new curl report contains a single result at the JSON root, while the other 13 contain `results` arrays. Keep the outer `@(...)` to normalize both formats. Use explicit totals, not dictionary property enumeration.

```powershell
$files = @(Get-ChildItem -LiteralPath $runDir -File -Filter '*.json' | Sort-Object Name)
$summary = [pscustomobject]@{ reportCount = $files.Count; measurementCount = 0; passed = 0; failed = 0 }
$entries = @(foreach ($file in $files) {
    $report = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    $measurements = @(if ($null -ne $report.PSObject.Properties['results']) {
        $report.results
    } else {
        $report
    })
    if ($measurements.Count -eq 0) { throw "Empty report: $($file.Name)" }
    $passedCount = 0
    foreach ($measurement in $measurements) {
        if ($measurement.passed -isnot [bool]) { throw "Invalid passed field: $($file.Name)" }
        if ($measurement.passed) { $passedCount++ }
    }
    $summary.measurementCount += $measurements.Count
    $summary.passed += $passedCount
    $summary.failed += $measurements.Count - $passedCount
    [pscustomobject]@{
        file = $file.Name
        measurements = $measurements.Count
        passed = $passedCount
        failed = $measurements.Count - $passedCount
    }
})
$entries | Format-Table -AutoSize
$summary | Format-List
if ($summary.reportCount -ne 14 -or $summary.measurementCount -ne 49 -or
    $summary.passed -ne 49 -or $summary.failed -ne 0) {
    throw 'Reproduction differs from the original 14/49/49/0 result. Inspect the new reports.'
}
```

The 49 API requests comprise 29 real-Ollama-environment requests (including outage, missing model, repeated baseline and recovery) plus 20 controlled-environment requests. The 20 provider calls counted in section 8 are a separate quantity; do not add them to the API request total. Timing-dependent differences require investigation, not fabricated passes.

Stop the experimental API and fault server using Ctrl+C. Close the dedicated terminals or restore their previous environment variables. Restore the original Ollama state if changed. Keep new reports and console/test logs separate from original evidence.

## 10. Acceptance boundary

A successful reproduction requires the expected protocol contracts, cancellation observations and attempt counts, intact original evidence and passing regression on the selected revision. Newly generated report hashes, timings and trace IDs need not match historical values. The final harness has stronger checks than its historical versions: reproducing the behavioral contract is not byte-for-byte replay of every earlier experiment.

Local reproduction does not establish production-grade availability, exact inference cancellation timing, load capacity or a universally safe retry policy. See [research limitations](README.md#16-limitations-and-technical-debt) and the [general cheatsheet](../../cheatsheets/reliability-cheatsheet.md).
