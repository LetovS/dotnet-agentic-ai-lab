# Methodology and reproduction

[Русская версия](methodology.ru.md) · [Research report](README.md) · [Evidence](results/README.md)

## Experimental protocol

1. Start Ollama and verify the installed model and loaded context (`ollama --version`, `ollama show qwen2.5:3b`, `ollama ps`). Keep the model tag, model ID/digest, quantization, runtime version, CPU/GPU placement, context, concurrency and keep-alive fixed. Save the command outputs for the next reproducibility snapshot.
2. Start the API with `AI:Ollama` pointing to the local Ollama endpoint, `Model=qwen2.5:3b`, and `ContextLength=4096`. Changing the registered singleton model/configuration requires restarting the API. The k6 `MODEL` environment variable labels results; it does not select the actual model on the server.
3. Run k6 with one VU, shared iterations, and the same scenario prompt for setup/warmup. Use the existing `tests/k6/generation-options.js`. Do not change multiple sampling controls during the same matrix. Keep other settings at baseline. The seed matrix uses the same fixed options; output-budget runs use the technical prompt.
4. Store the console JSON lines outside the repository until reviewed. Capture exact Git HEAD, dirty status, script hash, configuration and runtime details. The historical reports label `a36f78d`, but their final JS and local configuration were uncommitted; HEAD alone is not the script revision.
5. Separate HTTP checks from task evaluation. Compare exact response strings/hashes, not only character counts or similar names. Measure token counts and finish reasons through native diagnostics until the application exposes telemetry.

## Important: warm up with the measured prompt

For controlled sampling experiments, **use the exact same prompt in `setup()` and in the measured iterations**. Hold the model, message roles, system instructions, context configuration, and warmup options constant. The warmup request is not a measured iteration. Do not warm up with an unrelated `Reply with OK.` request unless intentionally testing a changed-prompt condition.

EXP-01d reproduced two stable output hashes with temperature 0 and seed 42, depending on whether the previous request used a different prompt or repeated the target prompt. Mean native prompt evaluation time changed from 313.10 ms to 64.07 ms (4.89x). This is consistent with prompt-prefix/KV-cache reuse, but does not prove the internal mechanism or guarantee identical outputs for every runtime.

A warm model and a warm prompt are different conditions. For 01.7, report cold model loading, warm model with a changed prompt, and repeated-prompt inference separately. Same-prompt warmup is a control for this experiment, not a requirement to duplicate every production request.

## Baseline and matrices

| Control | Baseline | Tested values |
|---|---:|---|
| Temperature | 0.8 | 0, 0.3, 0.8, 1.5 |
| TopK | 40 | 1, 10, 40, 100 |
| TopP | 0.9 | 0.2, 0.5, 0.9, 1.0 |
| Seed | 42 | 42, 42, 123 for the dedicated series |
| MaxOutputTokens | 128 | 32, 128, 512 for the technical prompt |
| ContextLength | 4096 | fixed for these experiments |

Temperature, TopK and TopP use eight measured iterations each: four values with seed 42, then four with seed 123. Seed and MaxOutputTokens use three each. Setup is outside the experiment matrix. The historical run sequence was not randomized. The original temperature series used an unrelated warmup; the optimized series and later matrices used the target prompt.

## Prompts

**Original creative prompt (EXP-01 through EXP-01d):**

```text
Suggest five original names for a .NET AI assistant
for an enterprise document management system.

Provide a short explanation for each name.
Answer in English.
```

**Optimized creative prompt (EXP-01e through EXP-04):**

```text
Suggest exactly five original names for a .NET AI assistant
for an enterprise document management system.

Format each line as:
Name - explanation of no more than five words.

No introduction or conclusion.
Answer in English.
```

**Technical prompt (EXP-05):**

```text
Explain Retrieval-Augmented Generation in detail.
Describe its architecture, components, indexing,
retrieval, generation, limitations and practical
application in an enterprise document management system.
```

## Running k6

From the repository root, after starting the API and installing k6:

```powershell
$commit = git rev-parse --short HEAD
$experiment = 'Temperature' # TopK, TopP, Seed, MaxOutputTokens
$report = Join-Path $env:TEMP ("generation-{0}-{1}.log" -f $experiment, (Get-Date -Format 'yyyyMMdd-HHmmss'))

Test-NetConnection localhost -Port 5005
k6 run `
    -e BASE_URL=https://localhost:5005 `
    -e MODEL=qwen2.5:3b `
    -e EXPERIMENT=$experiment `
    -e GIT_COMMIT=$commit `
    --log-format raw `
    --console-output $report `
    .\tests\k6\generation-options.js

Get-Content $report
Get-FileHash .\tests\k6\generation-options.js -Algorithm SHA256
git status --short
```

Repeat with each scenario name. If setup reports HTTP status 0, verify that the API is listening and check transport/TLS/timeout details. In the actual session two setup failures were resolved by restarting the stopped API. They are not inference failures or measured iterations. Keep TLS certificate validation enabled; use the development certificate on the local workstation.

Check that `setup()` uses the **target scenario prompt** with baseline options rather than `Reply with OK.`. The historical JS was edited during the research; the exact file is not included in this documentation-only snapshot. Verify the current implementation rather than assuming HEAD identifies the original script.

## Reproducing the diagnostic sequence

The optional [diagnostic script](reproduce-diagnostics.ps1) reproduces the request sequence against native Ollama and the existing application API. It uses the original prompt, a cap of 128, context 4096 and fixed temperature zero except for unrelated warmups. It supports Windows PowerShell 5.1 and PowerShell 7 (uses `SHA256.Create()` rather than the newer static `HashData` method). The file is a reconstructed reproduction aid; it has not been executed against the local services by the documentation author. The original three reports came from manually executed PowerShell diagnostics.

```powershell
# Start the API and Ollama with the documented configuration first.
.\docs\research\01-generation-options\reproduce-diagnostics.ps1
```

Expected *historical* pattern, not a hard-coded assertion: five native responses equal each other, five application responses match the native reference; each of two cycles with a different preceding prompt produces a different hash, then the repeated target prompt matches the native reference. A changed runtime/model may produce a different pattern. Save that result rather than treating deviation as a test failure.

## Metrics and limitations

- `durationMs` is k6 HTTP request duration; `waitingMs` measures waiting for the first HTTP response byte, not model time-to-first-token for non-streaming requests. Whole-run metrics can include setup. For cross-matrix means use measured result rows only.
- Native `total_duration`, `prompt_eval_duration`, and `eval_duration` are reported in nanoseconds (converted to milliseconds); generation rate = `eval_count / (eval_duration / 1e9)`. Compare these measurements separately from application wall time.
- Formal evaluation ignores blank separator lines, expects five `Name - explanation` lines and counts whitespace-delimited explanation words (hyphenated compounds count as one). Semantic relevance/originality are not certified. Use [evaluation.csv](results/evaluation.csv) for per-run counts and SHA256.
- One machine, one model, a single creative prompt and technical prompt, one or two observations per parameter/seed; no randomized repetitions, confidence intervals, or objective quality labels. Model runtime state was not fully instrumented. Model-loaded and repeated-prompt conditions are not the same; cold-load behavior was not measured here.
- In 01.7 record the actual provider model identity, input/output token counts, finish reason, load/prefill/decode durations, throughput, streaming TTFT, and context policy. Compare Qwen2.5:3b and Qwen3.5:9b with explicit thinking settings where supported; keep token budgets and scoring comparable and label differences in model size/quantization. Do not mix hidden/reasoning tokens and visible response characters.

## References

- [llama.cpp server documentation — cache_prompt and sampler options](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md): possible numerical differences from cache reuse; upstream behavior is not proof of the particular Ollama runner's implementation.
- [Tree of Thoughts: Deliberate Problem Solving with Large Language Models](https://arxiv.org/abs/2305.10601) (Yao et al., 2023): optional further study of explicit reasoning-path search.
