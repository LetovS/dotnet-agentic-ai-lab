# Baseline Benchmark — Design and Measurement Contract

[Русская версия](design.ru.md)

**Roadmap:** 01.7.1 — Benchmark Design & Environment  
**Issue:** #15  
**Date:** 2027-01-02  
**Branch:** `research/15-baseline-benchmark`  
**Initial application revision:** `547bed4922200bd4414aded547a34e6b93be2c32`

## 1. Objective

Establish a reproducible local inference and application performance baseline before introducing structured output, tools, agents and retrieval. Compare model and thinking profiles, model residency, prompt processing, generated-token throughput and client-observed latency. This is a measurement design, not an experiment report; no performance results are asserted here.

## 2. Environment

| Item | Observed or planned value |
|---|---|
| OS | Windows |
| CPU / RAM | Ryzen 5 5600 / 32 GB (previous lab environment; reconfirm before measured runs) |
| Inference | CPU only, to be verified for each loaded model |
| PowerShell | 7.6.11 |
| Selected .NET SDK | 11.0.101 |
| Application target | .NET 9 (unchanged) |
| Ollama CLI | 0.40.3 |
| Ollama server | Record `/api/version` before measurement |
| Provider endpoint | `http://127.0.0.1:11434` |
| API endpoint | `http://127.0.0.1:5006` (planned) |
| Runtime context | 4096 tokens (requested; verify loaded model) |
| Concurrent requests | 1 |

The initial CLI version check reported a connection warning. Later `list`, `show` and `/api/show` calls succeeded. Do not infer the server version or readiness from the CLI version alone. The observed empty `ollama ps` table is a point-in-time observation, not a guarantee of cold state for later requests.

### Models

| Property | Qwen2.5:3b | Qwen3.5:9b |
|---|---|---|
| Local ID prefix | 357c53fb659c | 56671c2ab938 |
| Parameters | 3.1B | 9.0B |
| Disk size (CLI display) | 1.9 GB | 6.6 GB |
| Architecture | qwen2 | qwen35 |
| Format / quantization | GGUF / Q4_K_M | GGUF / Q4_K_M |
| Advertised context length | 32768 | 262144 |
| Embedding length | 2048 | 4096 |
| Capabilities | completion, tools | completion, vision, tools, thinking |
| Thinking control | Not advertised | false, true; default true |

Record the full model digest, runtime version, requested parameters, actual residency and processor information during measurement. Disk size is not runtime memory. The models differ in architecture, generation and tokenizer as well as parameter count; the comparison cannot isolate parameter count as a causal variable.

## 3. Profiles and controls

| Profile | Model | Native `think` field |
|---|---|---|
| P01 | qwen2.5:3b | Omitted |
| P02 | qwen3.5:9b | false |
| P03 | qwen3.5:9b | true |

Compare P01 with P02 for ordinary generation and P02 with P03 for thinking overhead. The Qwen3.5 model metadata reports defaults `presence_penalty=1.5`, `temperature=1`, `top_k=20`, `top_p=0.95`, and thinking enabled. Override relevant options rather than comparing default settings unintentionally.

Proposed native baseline options (subject to pilot validation):

```json
{
  "num_ctx": 4096,
  "num_predict": 256,
  "temperature": 0,
  "top_p": 0.9,
  "top_k": 40,
  "seed": 42,
  "presence_penalty": 0,
  "frequency_penalty": 0,
  "repeat_penalty": 1.0
}
```

Use the same explicit messages across matched profiles. Record exact request bodies. Keep the provider and model versions unchanged throughout a measured series. Use `keep_alive: "10m"` for warm runs and an explicit unload for cold-model preparation. Verify CPU residency and context from `/api/ps` or `ollama ps`. Record other effective runtime options where observable; do not assume unsupported options are applied. A common seed is not a guarantee of determinism or identical output across models. Temperature zero reduces sampling variability but does not make all other runtime differences disappear.

The first probe is a buffered schema/metric check for P01 and P02, not a statistical benchmark. P03 receives a separate thinking probe and later measured runs. A thinking request that exhausts the output budget without producing final text is retained as a meaningful outcome, not silently discarded.

## 4. Residency and prompt conditions

| Condition | Preparation |
|---|---|
| Cold model | Unload the selected model; verify it is absent from `/api/ps`; send the measured request. |
| Warm model, varied prompt | Keep only the selected model resident; run an unmeasured warmup; use a fixed, predeclared sequence of prompt variants shared across profiles. |
| Repeated prompt | Keep the model resident and repeat the same full message sequence and options. |

Unload and verify between models. Do not kill unrelated services or unload unrelated models without agreement. Cold model means not resident in Ollama, not a cold OS file cache. A varied prompt does not guarantee a cache miss; capture the provider's cache counters when present. Prompt variants can differ in token counts even when similar in length. Keep sequence/order in evidence; use matched or alternating order where practical to reduce systematic drift.

## 5. Measurement contract

| Metric | Source / definition |
|---|---|
| HTTP outcome | Status, error body if any, completion flag and finish reason |
| Client total | Monotonic elapsed time from request start through full response read |
| Header latency | Elapsed time until client receives response headers, where supported |
| First generated fragment | Client-observed first nonempty thinking or content fragment in native streaming |
| TTFC | Client-observed first nonempty final-answer content fragment; record whitespace convention consistently |
| Thinking onset | First nonempty thinking fragment, when present |
| Native total/load/prompt eval/eval duration | Ollama terminal response, nanoseconds; convert to ms by dividing by 1,000,000 |
| Prompt tokens | Provider `prompt_eval_count`, plus `prompt_eval_cached_count` if supplied |
| Generated tokens | Provider `eval_count`; do not infer separate thinking-token counts from character counts |
| Decode throughput | `eval_count / (eval_duration / 1e9)` when eval_duration is positive |
| Model residency | `/api/ps`: size, VRAM size, context, processor where available |
| Answer quality | Per-prompt expected properties, assessed separately from transport and timing |

A buffered response cannot supply first-token latency. A first observable streamed chunk is a proxy, not necessarily the exact time at which the model generated its first token. SSE fragments and native NDJSON chunks are not guaranteed to correspond one-to-one with tokens. For thinking models distinguish first thinking output from first final answer. Preserve missing optional metrics as null, not zero. Do not subtract overlapping provider durations and label the remainder exact application overhead.

## 6. Experiment and acceptance design

- Use three pilot repetitions per new measured condition, then at least five measured repetitions for the primary comparison. Keep pilot and warmup results separate. The initial schema probe is not part of this count.
- Prepare a fixed prompt set with short factual, explanation and context-oriented tasks; freeze prompt text and expected properties before comparing models. Track finish reason, nonempty answer and quality separately. Do not select only fast or successful outputs after the fact.
- Report all attempted requests and failures; summarize comparable successful samples with sample size, median, min/max and variability. Five measurements do not support strong tail-latency or SLA conclusions.
- Compare direct native `/api/chat` with AgenticAI API buffered and streaming modes. For app/native comparison use only shared, verified effective options and matched messages; explicitly disclose any different templates, thinking behavior or provider defaults. Do not change the public API solely to expose benchmark telemetry.
- Set application retries to zero during performance measurement and record the request deadline. A timeout is a measurement outcome, not a silently retried run.
- Save request, raw response or stream, metadata, measurements and harness revision/hash outside the preserved evidence during execution. Copy finalized reports to the research evidence directory; compute SHA256 on the stored bytes. Keep original bytes stable through Git attributes.
- Do not claim internal computation stops at client cancellation, exact application overhead, code coverage, production throughput or general model superiority from this design.
- Preserve the existing regression suite; publish bilingual results, reproduction instructions and limitations in Research 04.

## 7. Out of scope

Concurrent load testing, production SLA, GPU optimization, distributed inference, fine-tuning, full quality evaluation, agent framework integration and .NET migration. No application changes are required for the initial native probe.

## References

- [Ollama Chat API](https://docs.ollama.com/api/chat)
- [Ollama Thinking](https://docs.ollama.com/capabilities/thinking)
- [Ollama Streaming](https://docs.ollama.com/capabilities/streaming)
- [Ollama Local FAQ](https://docs.ollama.com/faq)
