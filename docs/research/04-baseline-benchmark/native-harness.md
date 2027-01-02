# Native benchmark harness

[Русская версия](native-harness.ru.md) | [Design](design.md) | [Exploratory probes](native-probe.md)

**Roadmap:** 01.7.3 — Native Benchmark Harness · **Issue:** #15

The [PowerShell harness](../../../tests/experiments/Measure-OllamaBenchmark.ps1) measures direct Ollama `/api/chat` requests. It does not change application code or Ollama server configuration. Use PowerShell 7.4 or newer. Keep the loopback server running, all models unloaded, and other Ollama clients inactive. The default expected server version is 0.40.3; model digests are pinned to the observed local versions. The request explicitly sets `num_gpu=0`; residency, digest, context and runner are checked before warm measurements and after every request. These are point-in-time runtime observations, not continuous resource telemetry.

## Smoke test

Run from the repository root:

```powershell
$script = 'tests/experiments/Measure-OllamaBenchmark.ps1'
$tokens = $null
$errors = $null
$null = [System.Management.Automation.Language.Parser]::ParseFile(
    (Resolve-Path $script).Path, [ref]$tokens, [ref]$errors)
if (@($errors).Count -gt 0) { $errors | Format-List; throw 'Parser errors.' }

.\tests\experiments\Measure-OllamaBenchmark.ps1 `
    -Phase Smoke `
    -Mode Streaming `
    -Condition Cold `
    -PromptSet Fixed `
    -Repetitions 1 `
    -MaxOutputTokens 256
```

Expected: three recorded and valid measurements, zero warmups. No numerical latency threshold is imposed. P03 may return `length-without-final-text`, which is a valid observation, not an invalid measurement. A `length` response with text is also retained. Inspect the report for the actual answer, finish reason and profile consistency. Smoke results are excluded from the primary comparison. The script prints the temporary output directory's `report.json` path. Verify all models have been unloaded at the end with `ollama ps`.

## Measurement conditions

| Condition | Preparation |
|---|---|
| Cold | Each measurement starts with all models unloaded. Unload the selected model after the request. |
| WarmVaried | One distinct greeting warmup per profile, then the first N prompts from the fixed mixed set while the model remains resident. Requires `Mixed`. |
| Repeated | Prime the exact measured prompt and options immediately before each measurement, keeping the model resident across the pair. Prime requests are recorded separately. |

`-PromptSet Fixed` repeats Q01, whereas `Mixed` selects the first N distinct tasks (maximum five) for each profile. Thus mixed results represent matched tasks, not statistical replicates of one prompt. Use repeated independent runs or `Fixed` when measuring variability for the same task. WarmVaried does not guarantee a cache miss. Compare exact prompt IDs, conditions, budget, mode and model profile; use `prompt_eval_cached_count` to characterize reuse.

`-Profiles P01,P02` selects the ordinary-generation comparison; P03 enables thinking. `-Mode Buffered` uses a single JSON response and does not fabricate first-fragment timing. Keep `MaxOutputTokens=256` for the equal-budget comparison. A larger P03 budget is a separate series. The default `TimeoutSeconds=300` is an HTTP client safety deadline, not the application deadline. Invalid measurement stops the series after recording the available data; no automatic retry or silent sample replacement is performed.

## Evidence

`report.json` records actual server version, installed model metadata, script hash, application Git revision and dirty status, hardware inventory where available, prompt set, configuration, per-request results and counts. Each sample has an exact UTF-8 request entity, the response entity bytes exposed by HttpClient (`response.json` or `response.ndjson`, possibly partial on failure), a decoded text/thinking and chunk record file, runtime snapshots, and `measurement.json` with request and response SHA256. These bytes exclude HTTP framing and are not a packet capture. Runtime snapshots are reserialized JSON. Failed preparation may lack some files or metrics.

Client total is monotonic time through the body read. For Streaming, parse work between reads is included; for Buffered, final JSON parsing follows the body read. Chunk observation times use the read that supplied the newline (or EOF for a final nonterminated record); multiple chunks can share a timestamp. First generated, thinking and content times include any nonempty fragment, even whitespace; a separate non-whitespace content timestamp is recorded. None of these is exact model TTFT. Missing times remain null. Native durations are in nanoseconds. Decode rate uses the provider eval count; uncached prompt rate subtracts the reported cached count only when available and valid. Content and thinking character counts are not token counts.

`measurementValid` requires HTTP 200 with a complete read, a completed protocol, native metrics, verified runtime and no unexpected observable thinking for P01/P02. It does not require final text or establish semantic quality. `finalTextPresent` and `answerOutcome` are reported separately. Use the fixed task expectations for later manual quality review. No automatic evaluation, load generation, exact internal overhead, peak memory measurement, or statistical conclusion is implied.

Copy finalized evidence into the repository only after reviewing it. Do not overwrite the exploratory evidence or mix smoke, pilot and measurement series. Preserve SHA256 using the evidence-local `.gitattributes`. Actual smoke execution and acceptance must be performed on the target machine before committing the harness.
