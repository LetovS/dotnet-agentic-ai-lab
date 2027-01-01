# Generation options: an engineering investigation

[Русская версия](README.ru.md) · [Methodology](methodology.md) · [Mental models](mental-models.md) · [Evidence](results/README.md)

**Roadmap:** 01.4.7 / 01.4.8 · **Issue:** #7 · **Date:** 2027-01-01

This laboratory investigation asks how a small local LLM responds to generation controls, how reproducible its outputs are, and how to distinguish transport success from task quality. It is an exploratory engineering report, not a statistically representative benchmark. No model weights were modified.

## Implementation delivered in 01.4

Both non-streaming chat endpoints accept an optional `options` object with `temperature`, `topP`, `topK`, `maxOutputTokens`, and `seed`. Existing calls without options remain supported. HTTP validation is separate from application options and provider-specific mapping. `IChatClient` remains the inference boundary; the Ollama adapter configures `num_ctx` from validated server configuration, not from caller input.

Automated DTO, application, adapter/wire-contract, and HTTP integration checks were reported passing during implementation. They isolate provider behavior using fakes; the live tests below address real inference. Full Release regression, CI, merge and issue closure are separate acceptance gates. See the [roadmap](../../../ROADMAP.md).

## Environment

| Item | Recorded setup |
|---|---|
| Inference | Local Ollama, CPU-only, version 0.40.3 |
| Model | `qwen2.5:3b`, Q4_K_M, approximately 3.1B parameters; observed model ID `357c53fb659c` |
| Hardware | Ryzen 5 5600, 32 GB RAM; GPU not used |
| Context | 4096 tokens; separate configuration smoke checks also used 8192 |
| Runtime settings | One parallel request, keep-alive 10 minutes (reported local setup) |
| API | ASP.NET Core, Microsoft.Extensions.AI, OllamaSharp; `POST /api/chat` |
| Workload | k6, one VU; one setup request outside the experiment matrix |
| Recorded code reference | `a36f78d` in k6 metadata; experiment JS and local configuration were not yet committed |

The full script revision and exact runtime build/settings were not archived with every run. Model IDs and local configuration are observations from the session, not a complete environment manifest. See [methodology](methodology.md) for reproduction and limitations.

## Research chronology

| ID | Question | Observation |
|---|---|---|
| EXP-01 | What changes with temperature? | Eight valid HTTP responses, none contained all five complete name suggestions; two T=0 runs differed. |
| EXP-01a | Does native Ollama reproduce greedy output? | Five sequential calls, seeds 42/123, one identical text; all finished at 128 output tokens (`length`). |
| EXP-01b | Does the application path alter that result? | Five calls via ASP.NET Core, all matched the native response. |
| EXP-01c | Can the initial mixed-temperature anomaly be repeated? | Yes; first T=0 response differed from the reference, fifth matched. |
| EXP-01d | Does a different preceding prompt matter? | Two native cycles: different-prompt warmup followed by target prompt produced one hash; immediate repeat produced a different, stable hash. |
| EXP-01e | Can a more specific instruction improve task completeness? | Eight complete five-name answers, shorter responses and shorter latency; warmup methodology also changed. |
| EXP-02 | How does TopK change the outcome? | K=1 matched T=0 exactly; other settings produced different suggestions. |
| EXP-03 | How does TopP change the outcome? | P=0.2 matched T=0/K=1 for this prompt; not a general equivalence. |
| EXP-04 | Can a seeded stochastic response repeat? | A, A, B for seeds 42, 42, 123; matches corresponding results from earlier experiments. |
| EXP-05 | What changes with the output budget? | 32/128/512 limits produced progressively longer exact prefixes, with increasing latency; all texts appeared unfinished. |

## 1. Reproducibility and the prompt-cache investigation

The initial creative prompt requested five names and short explanations, with a 128-token output limit. Native diagnostics intentionally retained this prompt and budget. The sequence of seeds was 42, 42, 123, 123, 42, with temperature zero. All ten native/application responses had SHA256 `29B7FBCC68DB448F70A8471296D63EA4E68486B0D1B5886A6D7825C33CB16FB5`. Native evaluation speed averaged 16.02 tokens/s across five runs. Average total duration: native 8.081 s; application wall time 7.937 s. These are different measurement scopes and sequential series, not an overhead benchmark.

A different preceding prompt (`Reply with OK.`) was then inserted directly against Ollama. With the target request and its seed fixed, both cycles reproduced this pattern:

| Cycle | Target prompt phase | Prompt eval (ms) | Total (ms) | Matches reference |
|---:|---|---:|---:|---|
| 1 | After different warmup | 312.98 | 8190.25 | No |
| 1 | Immediate repeat | 64.03 | 7948.70 | Yes |
| 2 | After different warmup | 313.22 | 8105.24 | No |
| 2 | Immediate repeat | 64.11 | 7801.07 | Yes |

Mean prompt evaluation fell from 313.10 to 64.07 ms (4.89x faster; 79.5% less time). Mean total duration fell from 8147.75 to 7874.89 ms (3.35%). Each phase produced its own stable hash across both cycles. All four responses recorded 60 input and 128 output tokens. The full native, application and cache reports are in [results/kv-cache](results/kv-cache/).

**Observed:** output depends on the preceding request sequence in this environment, even with temperature zero and a fixed seed. The anomaly is reproducible without the application stack. **Hypothesis:** runtime prompt-prefix/KV-cache reuse and differences in numerical evaluation may explain the observation. The [llama.cpp server documentation](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md) describes how prefix caching can lead to different logits across batch sizes. We did not instrument Ollama's internal cache or establish the exact implementation-level cause. No production-code fix is justified by this evidence alone.

**Methodological correction:** subsequent k6 setup uses the same prompt as the measured scenario, instead of an unrelated short request. This standardizes the warmup sequence, not a guarantee of absolute determinism.

## 2. Prompt optimization

The creative prompt was changed to require exactly five names, each followed by a description of no more than five words, with no introduction/conclusion. The output cap remained 128. See [exact prompts](methodology.md#prompts).

| Metric | Original temperature run | Optimized temperature run |
|---|---:|---:|
| Complete five-name answers | 0/8 | 8/8 |
| Mean response length (UTF-16 units) | 614.75 | 273.25 |
| Mean measured request duration | 8.238 s | 3.660 s |
| HTTP success | 8/8 | 8/8 |

The comparable wall-clock totals for the **repeat** of the original scenario and the optimized scenario were 66.9 and 32.7 seconds (51.1% reduction, 2.05x ratio), including warmup. The optimized instruction and warmup strategy changed together, so their separate causal effects cannot be estimated. The public API returns text only; actual token savings and termination reasons are not available for these runs. Character count is not token count.

## 3. Sampling results

Each value was tested at seeds 42 and 123, other settings held at baseline (T=0.8, K=40, P=0.9, output cap=128). Mean request duration below excludes warmup. The complete response texts and exact durations are in the [evidence](results/README.md).

| Parameter | Values | Mean durations in seconds (same order) |
|---|---|---|
| Temperature | 0, 0.3, 0.8, 1.5 | 3.774, 3.458, 3.427, 3.979 |
| TopK | 1, 10, 40, 100 | 3.646, 2.883, 3.330, 3.131 |
| TopP | 0.2, 0.5, 0.9, 1.0 | 3.833, 2.965, 3.424, 2.997 |

T=0, K=1 and P=0.2 (each varied separately from baseline) yielded the exact same five-name response for both seeds: ElevateAI, InsightAI, StreamlineAI, VaultAI, XenoAI. P=0.2 does not mathematically imply a single eligible token; the observed output equality is prompt/model dependent. The remaining seed pairs generally differed in wording. We did not establish a monotonic relationship between any sampling control and latency, quality or diversity.

With all baseline settings identical, seed 42 yielded the same complete response in five measured requests across EXP-01e/02/03/04; seed 123 yielded another identical response across four measured requests. Within EXP-04, seed 42 repeated twice before seed 123. The controlled warmup was used throughout. These are repeatability observations, not a universal determinism guarantee.

## 4. Software testing vs AI evaluation

We separately assessed each creative response for exactly five nonempty `Name - explanation` lines, no extraneous prose, and descriptions of at most five whitespace-delimited words (hyphenated compounds count as one). "Strict" below means these **formal** checks only: English naming originality, factual accuracy, trademark availability and product suitability were not scored. Blank separator lines are ignored. Counts were recomputed from transcribed text.

| Series | HTTP success | Five suggestions / format | Descriptions ≤5 words | Strict formal compliance |
|---|---:|---:|---:|---:|
| Temperature optimized | 8/8 | 8/8 | 27/40 (67.5%) | 5/8 (62.5%) |
| TopK | 8/8 | 8/8 | 32/40 (80%) | 6/8 (75%) |
| TopP | 8/8 | 8/8 | 30/40 (75%) | 5/8 (62.5%) |
| Seed | 3/3 | 3/3 | 15/15 | 3/3 |

Notably, the stable greedy-like response violates the word limit in four of its five descriptions. Some other responses are also semantically weak despite satisfying format, such as a learning-platform name for a document assistant. HTTP 200 and reproducibility are not quality guarantees. Repeated baseline texts are not independent samples; do not aggregate these percentages as estimates of general model accuracy. The k6 checks measured transport and the response text property, not the formal evaluation above.

## 5. Output budget

A technical RAG explanation prompt replaced the creative prompt. Temperature 0.8, K=40, P=0.9 and seed 42 were unchanged. Each budget was exercised once, after a same-prompt warmup.

| MaxOutputTokens | Duration | UTF-16 units | Outcome |
|---:|---:|---:|---|
| 32 | 2.033 s | 157 | Partial introduction |
| 128 | 8.136 s | 662 | Start of architecture |
| 512 | 33.580 s | 2627 | More sections; ends mid-sentence |

All shorter outputs are exact prefixes of the longer response. Increasing the configured cap by 16x increased latency by 16.52x in this small experiment. Truncation by the cap is consistent with the results, but token counts/finish reasons were not captured in these HTTP reports. More budget lets generation continue; it neither changes the model weights nor guarantees a correct or complete answer. The generated RAG content is experimental output, not authoritative documentation of RAG.

## 6. Engineering conclusions and next steps

- Keep generation policy, application limits and provider-specific context configuration distinct. Do not equate reproducibility with correctness.
- Treat prompt design and output budget as resource-management levers. Evaluate success per task, not just HTTP latency or token throughput.
- Distinguish model-loaded and repeated-prompt conditions in performance testing. Record actual inference token counts, finish reason, prompt/decode timing and model identity in 01.7; measure TTFT in a streaming experiment, not from non-streaming HTTP waiting time.
- Validate model output at the application boundary; later work can use schema validation, domain rules, tool-backed evidence, bounded feedback/retries and human approval. These are future architecture directions, not implemented features.
- Optional LLM fundamentals reading and a chess/route analogy are in [mental models](mental-models.md).

**Scope decision for this handoff:** the five requested generation controls and the cache diagnostic are documented for Qwen2.5. Qwen3.5:9b comparison, explicit thinking-mode experiments, cold/warm benchmarking and larger evaluation sets are deferred to 01.7. No measurements for Qwen3.5 are claimed. Proceed to 01.5 (Streaming) after final 01.4 acceptance.

**Evidence boundary:** three original diagnostic JSON files are preserved. Five k6 logs are transcriptions from the console, not byte-identical exported files; original and repeat temperature observations are summarized separately. Retain the original local logs and record the actual committed script hash before publishing a fully reproducible snapshot.
