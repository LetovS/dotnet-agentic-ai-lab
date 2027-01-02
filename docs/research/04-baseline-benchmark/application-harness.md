# Application benchmark — design, calibration and harness (01.7.6)

Status: calibration 01.7.6.1–2, measurement harness 01.7.6.3 and local Smoke/Pilot 01.7.6.4 accepted on 2027-01-02. Issue #15. Main measurements 01.7.7 pending.

## Research question and boundary

Compare the public `/api/chat` and `/api/chat/stream` paths with a native Ollama request using the **actual upstream payload produced by OllamaSharp**. Do not subtract the previous direct-native benchmark from an application benchmark: effective generation options, transport, model state and work performed may differ.

The current API maps temperature, top-p, top-k, maximum output tokens and seed. Context length is set at client construction. The native harness additionally specifies GPU offload, penalties, thinking (where applicable) and keep-alive. Do not assume missing options equal the explicit native options. No production source, DTO, appsettings, dependency or solution changes are needed for calibration.

## Calibration topology

```text
Application: client -> AgenticAI.Api :5006 -> relay :11436 -> Ollama :11434
Replay:      client -----------------------> relay :11436 -> Ollama :11434
```

The laboratory relay accepts only loopback POST `/api/chat` for P01 (`qwen2.5:3b`), no generic forwarding. It inserts `options.num_gpu = 0` if absent or null, rejects a nonzero value, preserves all other semantic fields and records both original and effective request bytes. A JSON reserialization may change whitespace/escaping. This is an explicitly controlled CPU-only experiment, not the untouched deployed request. No thinking, keep-alive or penalty overrides. The replay sends the original captured request through the same normalization path and must produce an identical effective request SHA-256.

One request at a time; no relay retries; disable application retries in the calibration process. The relay forwards upstream status, content type and entity bytes, not original HTTP wire framing or all headers. It flushes streaming reads, but writes evidence before completing its handler. **Calibration-v1 is not suitable for latency measurement.** Deferred-v1 below is the measurement mode.

## Local reproduction (Windows / PowerShell 7.4+)

Stop any existing lab API and other Ollama consumers. `ollama ps` must be empty. Use three shells at the repository root. Start a fresh relay for each calibration run.

Shell 1 (calibration mode):

```powershell
Remove-Item Env:Benchmark__DeferredCapture -ErrorAction SilentlyContinue
dotnet run --project tests/experiments/OllamaBenchmarkRelay/OllamaBenchmarkRelay.csproj --configuration Release --no-launch-profile
```

Shell 2 (process-scoped configuration, no repository changes):

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:DOTNET_ENVIRONMENT = 'Production'
$env:AI__Ollama__Endpoint = 'http://127.0.0.1:11436'
$env:AI__Ollama__Model = 'qwen2.5:3b'
$env:AI__Ollama__ContextLength = '4096'
$env:AI__Reliability__MaxRetries = '0'
$env:AI__Reliability__RequestTimeoutSeconds = '180'
dotnet run --project src/AgenticAI.Api/AgenticAI.Api.csproj --configuration Release --no-launch-profile -- --urls http://127.0.0.1:5006
```

Shell 3:

```powershell
Invoke-RestMethod http://127.0.0.1:11436/__benchmark/health
Invoke-RestMethod http://127.0.0.1:5006/api/health
.\tests\experiments\Measure-ApplicationProbe.ps1 -ExpectedServerVersion '0.40.26'
```

Four cold calls: Buffered application, Buffered replay, Streaming application, Streaming replay. Cold means Ollama residency is empty, not cold OS page cache. Q01 is the same synthetic prompt as in the native harness. Each call checks the runtime, then unloads P01 only. Do not run Swagger, other clients or Ollama desktop inference during calibration.

Acceptance: `passed=True`, `completedModes=2`, no run/cleanup errors; one upstream request per call; pinned version and digest; CPU-only, context 4096, expected runner; actual mapped options and user message verified; original/effective request hashes equal within each replay pair; valid upstream terminal and public JSON/SSE; public text exactly matches its own upstream content. Text equality between independent inference requests is observed, not required. The actual upstream `stream` field and native response content type are evidence, not assumed from the public endpoint. A null/missing upstream stream field must be resolved from observed content type in measurement design.

Keep the entire probe output folder printed by the script (report and four sample directories). If a call fails before capture is copied, also preserve the original relay capture directory printed by shell 1. Send report and captured requests/response entities; do not use private prompts or credentials. Stop both processes after calibration; close the configuration shell or remove its temporary environment overrides. `ollama ps` should be empty.

## Design requirements for the paired harness (01.7.6.3–4)

- Use P01 and Q01–Q05; fixed application options and recorded effective native request. Measure both buffered JSON and SSE as separate strata. If the provider streaming mode differs from the public mode, retain that fact; do not silently force a different mode.
- Capture per-task/mode request once, verify identical effective bytes on every measurement. Use a matched native replay through the same relay, with explicit CPU-only instrumentation. Warm the application process separately; prime each route immediately before measuring. Alternate application/replay order across paired tasks. Verify version/digest/residency/context and cached input tokens, generation counts and response content.
- Measure headers, first nonempty text fragment and first nonwhitespace text for streaming, terminal/EOF total; retain raw response entities, decoded text and native terminal metrics. Buffered TTFC is unavailable. Chunk count is not token count. Native durations and client monotonic time are different clocks/scopes.
- Separate protocol validity and pair comparability. Retain mismatched texts/token counts/cache states as evidence; do not treat mismatched pairs as clean overhead measurements or auto-retry to get a desired result.
- Report paired client latency difference and client/native timing residual as descriptive measures, not exact isolated .NET CPU time. Both include transport and measurement instrumentation; provider timing varies. A controlled provider can be added later to isolate application processing cost.
- Do not merge this relay-based dataset with the prior direct-native baseline. Do not extend to P02/P03 until effective thinking policy can be controlled and verified.

The existing native benchmark remains unchanged. Calibration is not a performance series.

## Observed calibration (2027-01-02)

Source: `application-calibration-evidence.zip`, original run `application-probe-20270102-192553-9769578e`. The report matches the separately supplied report byte for byte. All 20 captured request/response entity files match their recorded SHA-256 values; all four runtime snapshot pairs and decoded outputs were independently checked. The calibration ran on Git `f990e18925ff8380d2d0e17a9e4988990b40aa80` (dirty: calibration sources were not yet committed), Ollama 0.40.26. Historical relay source SHA-256: `D3BEA47F301A9F5806AF9D8713609C1BDCA82FD5FFDE2F21B5E99059D74BBCEA`; probe SHA-256: `1F5E8050B30FE2B858202C13F872C1D89D36460BC6F682F59C16DE07E2F32C4B`. Keep the original archive separate from measurement evidence.

Observed upstream contract: model P01, one user message, options `num_ctx=4096`, `temperature=0`, `seed=42`, `num_predict=256`, `top_k=40`, `top_p=0.9`; explicit `stream=false/true`; `CustomHeaders={}`. No penalties, keep-alive or thinking fields. Relay inserts only `num_gpu=0`. Both modes produced HTTP 200, normal terminal records, 52 prompt tokens, zero cached prompt tokens and 38 generated tokens. All four texts were identical. This is text identity, not proof of answer correctness. All before snapshots empty, all after snapshots pinned P01, VRAM 0, context 4096, runtime runner `llamacpp`. The application upstream buffered call spent 3930.609 ms in model loading versus 1820.455 ms for replay; do not interpret the difference as application overhead.

## Implementation 01.7.6.3 — deferred capture and timed replay

`OllamaBenchmarkRelay/Program.cs` now supports `Benchmark__DeferredCapture=true`. The default calibration mode remains compatible with `Measure-ApplicationProbe.ps1`. Health reports `captureMode` and `pendingCaptureIndex`. The deferred relay allows one pending sample; it returns its upstream body without writing sample files, then refuses another inference call until `POST /__benchmark/persist/{index}` persists the pending bytes. Persistence is explicitly triggered only after the benchmark client's timer has stopped. Memory capture is bounded by the existing request and response limits. Do not stop a relay with pending evidence. On failures preserve the relay directory as well as the client report; an interrupted process may lose an unpersisted capture.

`Measure-ApplicationBenchmark.ps1` uses the real discovery request for every replay. It requires the observed calibration contract, exact original and effective byte hashes on every subsequent call, one capture per request, correct public/native terminal protocol, exact client/upstream text identity, resident P01 with VRAM 0/context 4096, and the expected runtime version. No production code is changed.

For each mode/task group, one Application discovery warms the endpoint and captures the actual payload. For each pair, alternate A/R and R/A across the run; each arm receives its own exact-request warmup followed immediately by the measured call (with evidence validation and runtime snapshots outside the measured interval). The first discovery starts unloaded; subsequent calls require residency. The same pooled client and relay are used; no concurrent calls, no automatic retries by the harness. Application retries must be disabled via the launch configuration. No assumption of exact cache equivalence: check it in the returned metrics.

The client records monotonic headers and read-completion timestamps in memory and stops at response EOF. Only after that does it persist, hash and parse the captured entities. For streaming, the time of a full SSE event or NDJSON record is the timestamp of the read containing its closing delimiter; a final NDJSON record without LF is observed at EOF. UTF-8 byte offsets are used, not character indices. Multiple frames in one read can have the same timestamp. `firstContentMs` is the first nonempty text fragment; `firstNonWhitespaceContentMs` is distinct. Buffered TTFC and terminal event time remain null. Chunk/event count is not token count. All timings still include client/runtime scheduling, transport, in-memory relay buffering and application serialization; this is not an uninstrumented direct-native benchmark.

Per sample, save client request/response, read checkpoints, streaming frames, before/after runtime snapshots, upstream request/effective request/response and manifest, decoded text and measurement record. Report `results` includes discovery, warmup and measurement; `pairs` references the two measured and two warmup records. Pair comparability requires identical effective requests, equal prompt counts, equal positive cached counts, equal generated counts, equal final texts, both warmup texts equal to their corresponding measured texts, and normal stop in both measured and warmup responses. A non-comparable pair remains recorded, not silently retried or erased. A valid text-bearing `length` result is retained but excluded from comparable pairs; missing final text, bad protocol, unexpected request shape or environment drift aborts the run with partial evidence.

Let A and R be the application and replay arms. Record `clientDeltaMs = clientA - clientR`, `nativeDeltaMs = nativeA - nativeR`, and `residualDeltaMs = (clientA-nativeA) - (clientR-nativeR)`. Streaming also records `ttfcDeltaMs`. Retain negative values; report by mode and task, not as exact .NET CPU time. Separate provider variation from client-side residual; the two clocks have different measurement scopes and streaming work overlaps. Comparability is not a guarantee of statistical causal isolation. Use multiple paired observations and report spread; do not interpret a single pair as a robust overhead estimate. Quality evaluation remains separate.

## Smoke/Pilot 01.7.6.4 and Measurement 01.7.7

Stop the old relay and application. Use Release, three PowerShell 7 terminals from the repo root, no other Ollama consumers, empty `ollama ps`. Start a fresh relay for **each** run. Set warning logging in both processes to avoid verbose request logging in the timed path (this is a declared launch condition, not verified by the harness). Restart the application as well between Smoke/Pilot/Measurement for a consistent process warmup. Build before launch.

```powershell
# Terminal 1
$env:Benchmark__DeferredCapture = 'true'
$env:Logging__LogLevel__Default = 'Warning'
${env:Logging__LogLevel__Microsoft.AspNetCore} = 'Warning'
dotnet run --project tests/experiments/OllamaBenchmarkRelay/OllamaBenchmarkRelay.csproj --configuration Release --no-launch-profile
```

```powershell
# Terminal 2
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:DOTNET_ENVIRONMENT = 'Production'
$env:Logging__LogLevel__Default = 'Warning'
${env:Logging__LogLevel__Microsoft.AspNetCore} = 'Warning'
$env:AI__Ollama__Endpoint = 'http://127.0.0.1:11436'
$env:AI__Ollama__Model = 'qwen2.5:3b'
$env:AI__Ollama__ContextLength = '4096'
$env:AI__Reliability__MaxRetries = '0'
$env:AI__Reliability__RequestTimeoutSeconds = '180'
dotnet run --project src/AgenticAI.Api/AgenticAI.Api.csproj --configuration Release --no-launch-profile -- --urls http://127.0.0.1:5006
```

```powershell
# Terminal 3, Smoke first
Invoke-RestMethod http://127.0.0.1:11436/__benchmark/health
Invoke-RestMethod http://127.0.0.1:5006/api/health
ollama ps
.\tests\experiments\Measure-ApplicationBenchmark.ps1 -ExpectedServerVersion '0.40.26' -Phase Smoke -Modes Buffered,Streaming -PromptCount 1 -PairsPerPrompt 1
```

Health must show `deferred-v1`, count 0, inactive and no pending capture. Smoke: 2 discovery, 4 warmup, 4 measured, 2 pairs, 10 total valid requests. Inspect reports and raw evidence before Pilot. Restart both processes with the same configuration, then:

```powershell
.\tests\experiments\Measure-ApplicationBenchmark.ps1 -ExpectedServerVersion '0.40.26' -Phase Pilot -Modes Buffered,Streaming -PromptCount 2 -PairsPerPrompt 2
```

Pilot: 4 discovery, 16 warmup, 16 measured, 8 pairs, 36 total valid requests. Each mode/task has A/R and R/A order. Acceptance: cardinality, all request/protocol/environment checks, no run or cleanup errors, no pending capture, empty `ollama ps`. Review any non-comparable pairs; do not rerun merely to remove variation. Save full reports and sample folders. Only after local acceptance commit the changed harness and calibration documents. `Measurement` requires clean Git state and checks commit/status/source hashes again at end. Main matrix for 01.7.7, confirmed after Pilot: five prompts, both modes, four pairs per prompt/mode: 40 pairs, 80 measured, 80 warmup and 10 discovery (170 total). Local Release build, Smoke and Pilot succeeded. The authoring environment has no .NET or PowerShell runtime; execution evidence is from the local Windows host.

## Local acceptance (2027-01-02)

| Run | Requests | Measurements | Comparable pairs | Run / cleanup errors |
|---|---:|---:|---:|---:|
| Smoke | 10/10 | 4/4 | 2/2 | 0 |
| Pilot | 36/36 | 16/16 | 8/8 | 0 |

Both runs used Ollama 0.40.26, P01, context 4096, CPU-only, `deferred-v1`, `WarmRepeated` and Git `f990e18925ff8380d2d0e17a9e4988990b40aa80` with `gitDirty=true` (harness not yet committed). Script SHA-256: `42D7C1436319C26743F961D81231F1825B798ED9FFA2C58A3B0C9FDE63711C5C`. Relay source SHA-256: `B9D8FDFF5AC447C986EE767080E5D30570676830126B5CE172935E9156314618`. Pilot report SHA-256: `d47f5f6a3b4bc81535e95b5b5ec4d0755f695a06d4f49cd1af6eb5e0166a9595`.

Pilot evidence: `application-benchmark-20270102-195314-df5cb489.rar` (415 files). Independent inspection verified 180/180 request/response entity hashes, all 36 measurement records against the report, original/effective request shape, runtime snapshots, public/upstream text identity, 210 client SSE events and 168 client NDJSON records, stream frame read timestamps, eight pair references and paired latency arithmetic. All measured Q01 calls used 52 prompt tokens, 51 cached and 38 generated; Q02 used 45, 44 and 4 respectively. Q02 returned `391`; Q01 text matched across paths, but its explanation of HTTP 502 lacks explicit upstream-gateway semantics. Text identity is not a quality pass.

Pilot residual delta (milliseconds; two pairs per task/mode):

| Mode | Q01 mean | Q02 mean | Overall mean | Median | Min | Max |
|---|---:|---:|---:|---:|---:|---:|
| Buffered | 2.76945 | 1.13805 | 1.95375 | 1.86550 | 0.85120 | 3.23280 |
| Streaming | 1.16795 | -0.04340 | 0.56228 | 0.82180 | -0.82900 | 1.43450 |

These are pilot diagnostics, not the primary dataset. Negative residual deltas are retained. The result is a difference of timing residuals, not an isolated .NET execution time. Warning logging and Release process configuration are declared launch conditions; source hashes do not independently attest the exact running binary. The local stale Relay build was resolved by cleaning/rebuilding; health must include `captureMode=deferred-v1` before any measurement. PowerShell environment names containing dots require `${env:...}` syntax, corrected above. No runtime source changes were necessary after the Pilot.

## Main run (01.7.7)

Commit the accepted scripts, relay project and updated documentation first. Confirm the working tree is clean. Stop both processes and start fresh Release processes as above with the same environment variables. Verify Relay count 0, inactive, pending null, deferred-v1, API healthy, and `ollama ps` empty. Run in PowerShell 7:

```powershell
.\tests\experiments\Measure-ApplicationBenchmark.ps1 -ExpectedServerVersion '0.40.26' -Phase Measurement -Modes Buffered,Streaming -PromptCount 5 -PairsPerPrompt 4
```

Expected: 170 valid requests (10 discovery, 80 warmup, 80 measured), 40 completed pairs, no run or cleanup errors. Report comparable/non-comparable counts honestly; 40 comparable pairs is desirable, not a reason to discard or repeat valid mismatches. Keep all raw evidence and report files. Do not mix Smoke/Pilot into primary statistics. Analyze by mode and task; the modes are measured in separate blocks, with two A/R and two R/A pairs per group. No concurrency, other model, uninstrumented direct-native or conversation endpoint performance claims follow from this design.
