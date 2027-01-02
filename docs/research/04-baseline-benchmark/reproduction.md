# Reproduction and acceptance

[Русская версия](reproduction.ru.md) · [Report](README.md)

## Offline (required for documentation acceptance)

From the repository root, with Python 3.10+:

```powershell
python .\docs\research\04-baseline-benchmark\analyze.py
```

Expected: `PASS: 2904 archive members verified; 60 native requests (45 measured); 170 application requests (80 measured), 40 comparable pairs; 970 primary entity hashes.` The script reads ZIPs without extracting, checks their SHA256, every member's SHA256, original report entity hashes, primary request shapes, runtime snapshots, native protocol, public SSE/JSON, cached counts, pair order, decoded content and derived timing arithmetic. The four supplementary reports are integrity-checked, not pooled into main statistics. `--output <directory>` writes derived files elsewhere. The analysis is deliberately pinned to this historical dataset, not a general ingest pipeline for arbitrary future runs. Manual quality annotations are separately versioned; do not treat their labels as generated metrics.

## Live native reproduction (optional, independent new data)

Use the source revision recorded in the report, PowerShell 7.4+, the pinned model digests, Ollama 0.40.26, loopback and no other Ollama consumers. See [native harness](native-harness.md). The script's historical default expected version is 0.40.3, so override it explicitly. Do not downgrade/update silently. First run Smoke and verify empty `ollama ps` after each run. Record actual environment and retain partial failures. Run from a clean tree:

```powershell
$common = @{
    ExpectedServerVersion = '0.40.26'
    Phase = 'Measurement'
    Mode = 'Streaming'
    PromptSet = 'Mixed'
    Repetitions = 5
}
# EXP-01..03 (10, 12, 20 total records)
foreach ($condition in @('Cold', 'WarmVaried', 'Repeated')) {
    .\tests\experiments\Measure-OllamaBenchmark.ps1 @common `
        -Profiles P01,P02 -Condition $condition -MaxOutputTokens 256
}
# EXP-04 (6 records)
.\tests\experiments\Measure-OllamaBenchmark.ps1 @common `
    -Profiles P03 -Condition WarmVaried -MaxOutputTokens 256
# EXP-05 (12 records)
.\tests\experiments\Measure-OllamaBenchmark.ps1 @common `
    -Profiles P02,P03 -Condition WarmVaried -MaxOutputTokens 1024
```

## Live application reproduction (optional)

Follow [application harness](application-harness.md) for all three Release terminals, corrected PowerShell environment syntax, clean relay session, process restart, CPU-only capture, disabled retries and health gates. Run with Ollama 0.40.26, model P01 and the recorded application revision. Smoke and Pilot before main on any changed environment. Main command:

```powershell
.\tests\experiments\Measure-ApplicationBenchmark.ps1 `
    -ExpectedServerVersion '0.40.26' -Phase Measurement `
    -Modes Buffered,Streaming -PromptCount 5 -PairsPerPrompt 4
```

Expect 170 requests, 80 measured, 40 completed pairs, no run or cleanup errors. Report non-comparable pairs as observed. Do not overwrite or replace the historical data to make new numbers match. New runs may differ even with the same seed. The relay is experimental and must remain loopback-only.

## Evidence layout

| File | Purpose |
|---|---|
| `native-main.zip` | Original supplied ZIP, five reports and 60 samples (365 files) |
| `application-main.zip` | Main RAR repacked byte-for-byte at member level (1956 files) |
| `application-calibration.zip` | Original 33-file calibration ZIP |
| `application-smoke.zip` | 115 captured files plus original report |
| `application-pilot.zip` | Repacked 415-file Pilot RAR |
| `native-smoke.zip` | 18 captured files plus original report |
| `native-pilot-*.json`, `native-compatibility-smoke.json` | Four original preparation reports; raw samples not supplied |
| `probes/manifest.json` | Separate, already committed exploratory probe dataset |

All entries except the pre-existing probes are listed in `evidence/manifest.json`. Preserve original report bytes; evidence-local `.gitattributes` disables text conversion. Data is synthetic, but paths and machine metadata are retained for integrity. Review before publishing externally; do not redact original data in place. The version-drift abort and stale Relay build are documented observations, not missing primary samples.

## Final repository gate

Apply only the supplied changed/new files. Inspect `git status`, run the offline analysis, compare generated outputs, build and test Release, including a separate relay project build if needed. Commit with `docs(evaluation): document baseline benchmark results` and roadmap step `01.7.9` / `Refs #15`. Publish a draft with `research` represented by the allowed Conventional Commit type `test(evaluation): benchmark native and application llm paths`; verify local/CI checks, review PR, squash into develop and close Issue #15 only after actual merge. See [workflow](../../../scripts/github/README.md). Historical 345 tests were last confirmed at 01.6, not newly executed here. The .NET 10 LTS migration remains P0. No claim of current remote PR/Issue status is made by this documentation.
