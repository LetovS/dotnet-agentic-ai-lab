# Native Ollama metrics — exploratory probes

[Русская версия](native-probe.ru.md) | [Measurement design](design.md)

**Roadmap:** 01.7.2 — Native Ollama Metrics · **Issue:** #15 · **Date:** 2027-01-02

## Observations

The server version was confirmed through `/api/version` (0.40.3). The first two buffered requests used automatic offloading. Runtime snapshots showed nonzero VRAM placement. The CPU-only repeat explicitly added `num_gpu: 0`; `/api/ps` confirmed `size_vram: 0`, context 4096 and `llamacpp` for all three profiles. Both models retain their original full digests. The prompt and all other explicit options were unchanged. P01 omits `think`; P02 sets `false`; P03 sets `true`.

This discovery adds `num_gpu: 0` to the native CPU-only measurement contract in [design.md](design.md). An empty `/api/ps` before each request confirms unloaded models, not a cold OS file cache. A screenshot is not an interval-average CPU or memory measurement.

| Series | Profile | Client ms | Load ms | Prompt ms | Decode ms | Prompt tokens | Cached | Eval tokens | Decode tok/s | Finish |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| Auto-offload | P01 | 25433 | 20519.445 | 3471.754 | 1430.964 | 52 | 0 | 39 | 27.25 | stop |
| Auto-offload | P02 | 22174 | 9032.802 | 1085.775 | 12051.030 | 35 | 0 | 74 | 6.14 | stop |
| CPU-only | P01 | 4799 | 2061.351 | 446.264 | 2286.897 | 52 | 0 | 38 | 16.62 | stop |
| CPU-only | P02 | 18836 | 5092.339 | 1082.793 | 12656.347 | 35 | 0 | 68 | 5.37 | stop |
| CPU-only | P03 | 50430 | 5135.524 | 869.672 | 44420.979 | 33 | 0 | 256 | 5.76 | length |

Provider durations are converted from nanoseconds; client durations are integer milliseconds reported by the probe stopwatch. All requests completed at the protocol level. Native streaming timings were not measured in these buffered probes.

## Key findings

- Offload fractions differ substantially: approximately 60% and 6% VRAM placement for the two auto-offload profiles. These percentages describe residency, not processor utilization. CPU-only residency is verified independently. The auto-offload decode rates were higher in these individual observations, but initialization, OS file cache, output lengths and run order were not controlled. Do not infer a general speedup or a GPU penalty from one request per profile.
- CPU-only P01 used 2,164,166,490 bytes of reported runtime size; P02 and P03 used 6,171,079,473 bytes. This is model runtime accounting, not total process RSS or whole-system memory.
- CPU-only P01 and P02 produced different prompt and output token counts despite the same prompt and explicit generation options. The comparison includes model architecture, tokenization and templates. P02 provided a more precise explanation of HTTP 502; P01 did not follow the two-sentence requirement. This is qualitative evidence for one prompt, not a general model quality ranking.
- P03 ended with `done=true`, `done_reason=length`, `eval_count=256`, a nonempty thinking field (956 characters) and empty final content. It is a valid protocol response but not a usable final text answer. Preserve it as a budget-exhausted outcome; never treat it as a transport failure or silently increase the limit. No separate thinking-token count is available from this response.
- Future native streaming measurements distinguish first generated fragment, first thinking fragment and first final content. Report absent final content latency as null. Use fixed output budgets within a measured series; a larger thinking budget is a separate experiment.

## Evidence and limits

[Probe manifest](evidence/probes/manifest.json) records five probes and SHA256 hashes of the fifteen original JSON files. Client duration is transcribed from the console, not a field in those files. Files are preserved byte-for-byte; the local evidence attributes disable line-ending normalization. The initial benchmark branch was based on `547bed4922200bd4414aded547a34e6b93be2c32`; exact probe HEAD was not recorded. These exploratory runs are excluded from the statistical benchmark. No production code was changed.
