# Baseline Benchmark — LLM Fundamentals

[Русская версия](README.ru.md) · [Roadmap](../../../ROADMAP.md) · [Reproduction](reproduction.md) · [Evidence manifest](evidence/manifest.json)

**Roadmap 01.7 · [Issue #15](https://github.com/LetovS/dotnet-agentic-ai-lab/issues/15) · 2027-01-02.** Measurements and offline evidence review completed on the research branch. The final repository acceptance, CI and Issue closure must be verified through the normal PR workflow; this report does not claim that they have occurred.

## Executive summary

- 230 primary chat requests: 60 native (45 measured, 15 preparation) and 170 paired application/replay (80 measured, 90 preparation). All 125 main measurements were valid; 40/40 application pairs comparable. Seven native thinking samples exhausted the generation budget without final text. Preparation, probes, calibration, Smoke and Pilot do not contribute to primary statistics.
- On this CPU, the 3B model decoded about 2.75× faster than the 9B model without thinking in WarmVaried. Model loading and prefix reuse substantially changed first-content latency. Matching prompts do not guarantee identical outputs even with temperature 0 and seed 42.
- With Qwen3.5:9b, thinking produced no final answer in five tasks at 256 generated tokens; at 1024, only three produced final text, including an incorrectly sorted list. More computation is not proof of better quality.
- The measured additional application-path residual was +1.293 ms (Buffered) and +0.477 ms (Streaming), averaged over 20 pairs per mode. Model inference dominated this configuration. This is not a measurement of isolated .NET CPU time or a production SLA.
- The same incorrect answer to the retry-count task was reproduced on both paths in all 16 main application/replay measurements of Q03. Transport success, reproducibility and semantic correctness are separate outcomes.

## Research design and environment

The design was established before main measurement: [design](design.md), [native probes](native-probe.md), [native harness](native-harness.md), [application calibration and harness](application-harness.md). The application and inference runtime ran on the same Windows PC (AMD Ryzen 5 5600, 6 cores / 12 logical processors, about 32 GB RAM, GTX 1060 3 GB installed). CPU-only was enforced in the request and checked using `/api/ps` before/after; these are snapshots, not continuous telemetry. The two Q4_K_M model digests are recorded in the reports. Effective context 4096; Ollama 0.40.26 for all primary measurements; PowerShell 7.6.11. The native and application harnesses were executed from different clean Git revisions, respectively `f990e18925ff8380d2d0e17a9e4988990b40aa80` and `629fc0e39568476d9187c8dbe0bdda1fe50ec06f`. The application remained on the historical net9.0 baseline; .NET 10 migration is separate.

Native exploratory automatic GPU offload differed by model and cold run; no causal CPU/GPU speed comparison is claimed. Native Smoke/Pilot ran on 0.40.3; an attempted primary run rejected server-version drift to 0.40.26 before measurement (console observation, original failed report not supplied). A compatibility Smoke on 0.40.26 passed 3/3; all five main runs then pinned the new version. Do not mix the versions or infer an update speedup from one probe.

| Profile | Model | Thinking | Runtime resident size (observed) |
|---|---|---|---:|
| P01 | qwen2.5:3b (3.1B, Q4_K_M) | Not requested | 2,168,371,280 B |
| P02 | qwen3.5:9b (9.0B, Q4_K_M) | false | 6,187,856,689 B |
| P03 | qwen3.5:9b (9.0B, Q4_K_M) | true | 6,187,856,689 B |

Runtime-reported resident size is neither process working set nor peak RAM consumption. Model sizes, tokenizer lengths and templates differ. For all main samples `num_ctx=4096`, `num_gpu=0`, temperature 0, top_p .9, top_k 40, seed 42. Native additionally pins presence/frequency penalties to 0, repeat penalty to 1.0, keep_alive to 10m. Application upstream requests omit those four controls; their provider defaults are not assumed equal to native settings. Exact captured replay, not an earlier native sample, is the comparison baseline for the application path.

## 1. Native results

Each profile/condition/budget group contains five **different matched tasks**, not five independent repetitions of the same task. Cold means model unloaded from Ollama, not cold OS disk cache. WarmVaried uses a separate warmup and varied tasks; it is not guaranteed cache-free. Repeated primes the exact measured prompt. All native primary calls stream NDJSON. Mean TTFC is client-observed first nonempty final-text fragment, not internal model TTFT. Decode rate is pooled `sum(eval_count) / sum(eval_duration)` in tokens/s; short outputs do not get disproportionately high weight.

| Experiment | Profile | Budget | Mean total (ms) | Mean TTFC (ms) | Load (ms) | Prefill (ms) | Pooled tok/s | Cached / prompt tokens |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| Cold | P01 | 256 | 3141.35 | 2074.94 | 1665.99 | 404.21 | 17.63 | 0 / 267 |
| Cold | P02 | 256 | 9288.97 | 4942.12 | 4107.47 | 831.03 | 6.26 | 0 / 182 |
| WarmVaried | P01 | 256 | 1388.47 | 292.59 | 7.02 | 280.28 | 17.19 | 120 / 267 |
| WarmVaried | P02 | 256 | 5200.82 | 852.49 | 5.44 | 827.83 | 6.26 | 0 / 182 |
| Repeated | P01 | 256 | 1055.23 | 72.64 | 5.75 | 63.29 | 17.30 | 262 / 267 |
| Repeated | P02 | 256 | 4752.33 | 229.00 | 6.03 | 216.05 | 6.01 | 162 / 182 |

Repeated P01 cached all but one prompt token; P02 cached all but four. WarmVaried P01 reused 24 per task while P02 reused none. These observations are specific to templates/runtime and do not imply that changing prompts always misses cache. Cold→Repeated mean TTFC improved 28.56× (P01), 21.58× (P02). P01 Q04 changed from 42 to 33 generated tokens under exact matched request bytes; seed and temperature alone do not ensure identical output. P02 Q04 repeated total was slightly longer than WarmVaried despite shorter prefill. Keep output count and text in the analysis.

![Native mean total latency](results/native-latency.svg)

## 2. Thinking and generation budget

| Profile / budget | Mean total (s) | Mean first fragment (s) | Mean final TTFC (s) | Pooled tok/s | Generated tokens (sum) | Final text |
|---|---:|---:|---:|---:|---:|---:|
| P02 / 256 | 5.201 | .852 | .852 | 6.26 | 136 | 5/5 |
| P03 / 256 | 45.713 | .925 | — | 5.72 | 1280 | 0/5 |
| P02 / 1024 | 5.079 | .837 | .837 | 6.41 | 136 | 5/5 |
| P03 / 1024 | 97.541 | .817 | 47.242 (n=3) | 5.98 | 2894 | 3/5 |

At 1024, thinking generated 21.28× as many tokens, with 19.21× mean total time versus no thinking; the pooled decode speeds were of comparable magnitude. Q01 and Q04 stopped at length 1024 without final text (167.860 s / 176.163 s). Q02, Q03 and Q05 used 284, 267 and 295 generated tokens. Thinking's first observable fragment arrived quickly; final content arrived much later or not at all. The TTFC mean for P03/1024 is conditional on the three successful text deliveries, not the five tasks. `eval_count` includes generation as reported by the provider; thinking character counts do not measure separate reasoning token counts. `num_predict` limits generation, it does not force the model to emit that many tokens.

## 3. Application benchmark

The experimental loopback relay captures the actual OllamaSharp request, inserts only `num_gpu:0`, and sends the same effective payload for both arms. A = client → ASP.NET Core API → relay → Ollama; R = client → relay → Ollama. With the relay in deferred mode, disk persistence, hashing and parsing occur after the measured interval. Both arms still include relay buffering and HTTP transport. Each task/mode has discovery, four paired measurements with alternating A/R and R/A order, and a separate exact warmup per arm before every measurement. Modes are separate blocks. Retry disabled and Warning logging are declared launch conditions; source hashes are not binary attestation. 40 comparable pairs require matched effective request, equal prompt/cached/generated counts, positive cache reuse, normal finish, matching final text and matching warmup text. The actual primary series had no exclusions.

Define `clientDelta = clientA − clientR`, `nativeDelta = nativeA − nativeR`, `residualDelta = (clientA − nativeA) − (clientR − nativeR)`. Native duration is provider-reported; client duration is monotonic wall time to body EOF. Residual delta reduces influence of different inference durations but includes transport, scheduling, serialization, differing timer boundaries and possible overlapping work. It is not exact CPU time. Negative observations are retained. The SSE/NDJSON first-content time refers to the read containing the complete protocol delimiter, not an exact token time.

| Metric (ms) | Buffered (n=20) | Streaming (n=20) |
|---|---:|---:|
| Mean application total | 1130.991 | 1144.991 |
| Mean replay total | 1132.333 | 1125.806 |
| Mean client delta | -1.342 | 19.185 |
| Mean native delta | -2.635 | 18.708 |
| **Mean residual delta** | **1.293** | **0.477** |
| Median | 1.333 | .627 |
| P95 (linear interpolation) | 2.275 | 1.107 |
| Min / max | -.516 / 2.628 | -1.677 / 1.303 |
| Positive values | 19/20 | 17/20 |

Ratio of mean residual delta to mean replay total: .114% Buffered, .042% Streaming. These are ratios of means, not averages of per-request percentages. Streaming mean TTFC: application 79.531 ms, replay 76.904 ms; paired mean delta +2.628 ms, median +1.332 ms. Streaming's lower residual is not proof of lower application CPU consumption.

| Task | Generated tokens | Buffered mean residual delta (ms) | Streaming mean residual delta (ms) |
|---|---:|---:|---:|
| Q01 HTTP statuses | 38 | 1.578 | .363 |
| Q02 arithmetic | 4 | 1.817 | .524 |
| Q03 context | 2 | 1.612 | .555 |
| Q04 cancellation | 33 | .608 | -.090 |
| Q05 sorting | 8 | .851 | 1.033 |

![Application paired residual](results/application-residual.svg)

The local sequential measurements do not justify removing validation and reliability abstractions for latency alone. They also do not demonstrate capacity under parallel requests or the overhead of other application operations.

## 4. Quality review

[Manual annotations](quality-review.json) cover every distinct `(task, exact final text)` in the primary datasets (16 variants, including empty answers by task). [Derived review CSV](results/quality-review.csv) joins them to observation counts; this is a qualitative review, not a trained evaluator or a statistically independent accuracy score. The fixed task expectations come from the original reports. Text equality and valid completion are not a quality pass.

| Task | Expected | P01 | P02 | P03 (1024) |
|---|---|---|---|---|
| Q01 | Two short sentences: invalid upstream response vs temporary unavailability | Partial: vague 502 | Correct distinction, verbose | No final text |
| Q02 | `391` only | Correct | Correct | Correct |
| Q03 | `3` only | **2 (wrong)** | Correct | Correct |
| Q04 | Two concise points, cooperative cancellation and resource use | Relevant bullets, cooperation implicit | Relevant bullets, overclaims immediate abortion | No final text |
| Q05 | `alpha, beta, delta, gamma` | Correct order, no spaces | Exact reference | **gamma before delta (wrong)** |

For Q05 the reference includes spaces, but the prompt only demands comma separation; P01 passes ordering with a formatting caveat. Q03 demonstrates that every repeat can be consistently wrong. P03 at 256 had no final text for any of the five tasks. Across all native main runs, 38/45 final-text deliveries; 7/45 length without final text. All 80 application measurements returned final text. The 16 Q03 application/replay observations are not 16 independent tasks.

## 5. Engineering lessons and next work

| Observation | Application design implication |
|---|---|
| Model load and cached prefix matter | Measure residency, queueing, prefix structure; keep common instructions stable where appropriate. |
| Higher model size/thinking is not uniformly better | Start with explicit task-to-model mapping and measured quality thresholds; evaluate cascade, fallback and optional dynamic routing later. |
| First fragment ≠ final answer | Separate perceived responsiveness, completion, reasoning and semantic success in telemetry. |
| Token budget can prevent final output | Distinguish truncation/empty content from transport failure; combine token and deadline policies. |
| Deterministic wrong result | Use validated structured output and deterministic tools for arithmetic, sorting, authorization and business rules. |
| Small measured application residual | Preserve the composable reliability pipeline; measure before optimizing. |

Model Routing, Model Cascade, tool execution, structured output and RAG/KAG are **planned** capabilities, not implemented in 01.7. The recommended next step is the separately tracked P0 supported-framework migration (00.5), then Stage 02 classification and schema validation. Do not infer agent effectiveness from this baseline alone.

## 6. Threats to validity and evidence

One machine, CPU-only, one quantization per model, one runtime version for primary measurements, small English task set, sequential single-message requests, cache-resident paired comparison, separate mode blocks, no random order across all tasks, no concurrency, no energy/peak-RAM/production network telemetry. No statistical confidence claims from these small heterogeneous samples; P95 is descriptive. Absolute latency depends on scheduling and model state. Native and paired application experiments use different request defaults and measurement paths. The actual executed source hashes and clean revision are recorded, not independently signed binaries. Release/Warning/no retry are declared setup; no production traffic is used.

Raw archives preserve supplied file bytes. Repacked RAR contents are stored as ZIP, not the original RAR container bytes. All five native primary reports and main application report, complete samples, calibration, and available Smoke/Pilot materials are included. Native Pilot/compatibility Smoke raw bodies and the failed version-drift report were not supplied; only the four successful preparation reports and the reported drift observation are available for those runs. Exploratory probes remain in [their own manifest](evidence/probes/manifest.json). Archive hashes and internal member hashes are separate from the 970 original primary entity hashes. All primary raw samples, including no-text thinking responses and negative residual values, are retained. Local file paths are part of the original evidence; review evidence before any public release.

## 7. Offline reproduction and acceptance

```powershell
python .\docs\research\04-baseline-benchmark\analyze.py
```

Python 3.10+ standard library only. The script verifies 10 top-level evidence objects (six ZIPs and four preparation JSON reports), 2904 archive members and the primary sample/request/protocol/runtime/pair checks, reconstructs exact text and client frame timestamps, and writes [results](results/). It validates manual annotation coverage, not the truth of the labels. Live replay instructions: [reproduction](reproduction.md). Primary results are `native-summary.csv`, `application-summary.csv`, `application-pairs.csv`, all-sample tables and two SVGs. A repeat analysis should leave tracked outputs unchanged. No rerun of the model is necessary for acceptance of the historical dataset. Final local build/tests and PR/CI gate remain to be executed by the repository owner.
