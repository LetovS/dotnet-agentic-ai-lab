# Research 02 — Streaming vs Buffered Responses

[Русская версия](README.ru.md)

**Roadmap:** 01.5.7 — Streaming Experiments · **Date:** 2027-01-01

## Research question

Does streaming make the application respond earlier without changing the model output? What does it cost in end-to-end response time, and how regularly do text updates arrive?

In the application, the same provider-independent chat service uses `IChatClient.GetResponseAsync()` for buffered responses and `GetStreamingResponseAsync()` for incremental text. The HTTP API transmits `delta` SSE events followed by `completed` on successful enumeration. A chunk is not necessarily a model token. This study measures the delivery path through the real application and local Ollama instance, not the model's internal inference steps.

## Configuration and provenance

| Setting | Value |
|---|---|
| Application revision (reported HEAD) | `42e0849` |
| Model label | `qwen2.5:3b` |
| Context-length label | 4096 |
| Temperature / TopP / TopK | 0 / 0.9 / 40 |
| MaxOutputTokens / Seed | 256 / 42 |
| Transport | HTTPS loopback, HTTP/1.1 |
| Client | PowerShell 7.6.11, .NET 10.0.16 |
| Execution | Sequential requests, no concurrency |
| Experiment script | `tests/experiments/Measure-ChatStreaming.ps1` |

The exact script SHA256 recorded in all three reports matches the supplied script bytes:
`E48226F8FD970F9D87EAA8F356AF54A29A2F970BE362C9BE0A95BF64652887A4`.

Model and context length are report labels; the script does not independently query the live runner for them. The .NET version above is that of the measurement client, not the server. Git HEAD identifies the revision, not necessarily a clean working tree. These observations are from one local CPU environment and one model; the earlier generation-options study documents the local environment.

## Method

The chat scenario sends the same instruction as the last user message of the conversation scenario:

```text
Explain how Retrieval-Augmented Generation works in an enterprise document management system.
Cover document indexing, retrieval, generation and one limitation.
Answer in four concise numbered points, in English. No introduction or conclusion.
```

Conversation adds a system instruction (`Answer in English.`) and a preceding user/assistant exchange (`What does RAG stand for?` / `Retrieval-Augmented Generation.`). Exact payloads are preserved in the raw reports.

- Pilot: 1 chat pair.
- Main study: 4 chat pairs and 4 conversation pairs.
- Within each main series, alternate buffered → streaming and streaming → buffered.
- Immediately before **each** measured request, fully consume a warmup request using the identical endpoint, complete payload and generation options. Preserve warmup data but exclude it from the main statistics. This controls the preceding prompt condition, motivated by the previous KV-cache investigation; it is not proof of an identical internal cache state.
- Measure sequentially using `HttpClient` with `ResponseHeadersRead`. For buffered responses, first text is defined as availability of the complete parsed response. For streaming responses, record a timestamp for each parsed text event.
- Verify completion, exact response equality, response SHA256, chunk ordering and reconstruction.

In total, 36 requests: 18 measured requests (9 pairs) and 18 warmups. The main statistics use 16 requests (8 pairs), excluding the pilot. All requests completed successfully with HTTP 200.

### Metrics

- **TTFC**: client-observed time to the first nonempty text delta (not TTFT).
- **Total**: elapsed request time through complete response processing.
- **Headers**: time until the client's HTTP headers are available.
- **Inter-chunk gap**: difference between successive received text-event timestamps; the first chunk has no gap.
- **P95**: linear interpolation in the sorted pooled gap observations within each scenario.
- **First-text gain**: buffered total minus streaming TTFC. Percentage reduction and speed ratio use the ratio of the respective means.
- Response length uses .NET UTF-16 code units, not token counts.

## Results

| Series | Pairs | Buffered mean (ms) | Streaming TTFC mean (ms) | Streaming total mean (ms) | First-text wait reduction | Total time change |
|---|---:|---:|---:|---:|---:|---:|
| Pilot (chat) | 1 | 12141.31 | 99.86 | 12031.22 | 99.18% | -0.91% |
| Chat | 4 | 12036.68 | 98.02 | 12349.03 | 99.19% | +2.59% |
| Conversation | 4 | 11365.19 | 102.44 | 12225.25 | 99.10% | +7.57% |

First text arrives 122.79× earlier for chat and 110.95× earlier for conversation by the ratio of means. Mean saved waiting time is 11.939 s and 11.263 s respectively. The observed mean total response times are 0.312 s and 0.860 s longer with streaming. The experiment does not isolate transport overhead from inference/runtime variability.

All nine measured pairs have identical text. Across all measured requests, chat responses contain 1087 UTF-16 code units and share SHA256 `27125EA2EA027603C8F46D458DAFDEB2B64C9ED8360ADCC45E6FD102DAC31559`; conversation responses contain 1021 code units and share SHA256 `C5823A4F7F5E133A7C7DC311F3892CC2374C21653EA474BE097C5807BF432463`.

![Chat: cumulative text delivery](figures/chat-arrival.svg)

![Conversation: cumulative text delivery](figures/conversation-arrival.svg)

The solid lines use the actual delta timestamps and cumulative text lengths for each measured streaming run. Dashed lines show when the buffered response becomes available; they do not represent internal model progress.

### Stream cadence

| Metric (main series only) | Chat | Conversation |
|---|---:|---:|
| Chunks per response | 195 | 181 |
| Pooled inter-chunk gaps | 776 | 720 |
| Mean gap (ms) | 62.82 | 66.98 |
| Median gap (ms) | 61.50 | 64.54 |
| P95 gap (ms) | 70.02 | 84.95 |
| Max gap (ms) | 105.96 | 161.25 |
| Gaps > 100 ms | 1 | 8 |
| Mean headers latency (ms) | 97.19 | 101.36 |
| Mean last delta → completed (ms) | 61.79 | 64.03 |
| Mean completed → EOF (ms) | 2.12 | 2.15 |

A pooled mean interval of about 63–67 ms corresponds to about 15–16 text updates per second. It is not a measurement of tokens/s. The first delta is `1`, then `.` and ` Document`; TTFC is not time to the first complete word or meaningful sentence. The conversation series exhibits a longer tail and greater variability; the source data does not establish a causal link with conversation history.

### Repeated-prompt effect

The first buffered warmup of the pilot returned 790 code units instead of 1087; the first buffered warmup of the conversation series returned 760 rather than 1021. Both had the same complete payload and generation options as their following measured request. The remaining warmups and all measured responses were stable within their respective scenario. In all, 16/18 warmups match their measured counterpart.

This is consistent with the earlier observation that the preceding inference state can affect output even at temperature zero. It reinforces the identical-prompt warmup policy. The reports do not measure KV-cache state, `prompt_eval_count`, or batch execution details, so the exact mechanism is not demonstrated. Neither seed nor greedy decoding is a universal guarantee of reproducibility across runtime states.

## Hypotheses and conclusions

| Hypothesis | Result |
|---|---|
| H1: Streaming reduces first-text waiting time | Supported in all 9 measured pairs |
| H2: Total time remains of similar magnitude | Observed; streaming means are 2.59% and 7.57% longer in the main series; no formal equivalence test |
| H3: Buffered and streaming output matches | Exact equality in all 9 measured pairs, for this configuration |
| H4: Updates arrive at relatively regular intervals | Supported descriptively; median/P95 are reported along with tails |

The engineering result is a more responsive interface, not a 120× faster model. Use streaming for incremental interactive text; buffered responses remain useful when a complete answer must be validated or consumed atomically. No quality advantage is established by transport alone. The answers are examples, not validated RAG reference material.

## Limits and next research

Small repeated sample, one model, one local machine, a single payload per scenario, warm-state execution, no concurrency or reverse proxy. Client-side timing includes transport and parsing. No provider token counts, finish reason, internal prefill/decode timings or CPU/load telemetry; no inference on production throughput, exact SSE cost, cold starts or statistical equivalence. Streaming is tested on HTTP/1.1 loopback, not a deployment behind a reverse proxy. The pilot is kept separate.

Roadmap 01.7 will investigate cold/warm/repeated prompts, actual TTFT where observable, prompt/output token counts, tokens/sec, provider timing and model comparison. Reliability and timeout/retry policies belong to 01.6.

## Reproduce

From repository root, start the API and Ollama with the selected model/context configuration. Check actual provider configuration separately.

```powershell
pwsh -NoProfile -File .\tests\experiments\Measure-ChatStreaming.ps1 `
    -Scenario chat -Pairs 1 -GitCommit (git rev-parse --short HEAD)

pwsh -NoProfile -File .\tests\experiments\Measure-ChatStreaming.ps1 `
    -Scenario chat -Pairs 4 -GitCommit (git rev-parse --short HEAD)

pwsh -NoProfile -File .\tests\experiments\Measure-ChatStreaming.ps1 `
    -Scenario conversation -Pairs 4 -GitCommit (git rev-parse --short HEAD)
```

The script writes new timestamped JSON reports to the configured path (temporary directory by default). Preserve them separately. Verify the original recorded research and regenerate the CSV summaries with Python 3.10+ (standard library only):

```powershell
python .\docs\research\02-streaming\analyze.py
```

## Evidence

- [Pilot — original JSON](results/streaming-chat-20270101-220750.json)
- [Chat — original JSON](results/streaming-chat-20270101-220851.json)
- [Conversation — original JSON](results/streaming-conversation-20270101-221309.json)
- [Measured pairs](results/pairs.csv), [summary metrics](results/summary.csv), [warmup comparisons](results/warmup-comparison.csv)
- [Reproducible verification and calculations](analyze.py)

Raw reports are preserved byte-for-byte. The analysis verifies all 36 response hashes, lengths, all 18 streaming reconstructions (3398 text chunks), timestamp/gap consistency and nine measured pairs. CSV summaries are derived data.
