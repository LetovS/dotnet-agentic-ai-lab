# Agentic AI Lab

A .NET laboratory for building local LLM applications, AI agents, intelligent workflows, RAG, and knowledge-graph-based retrieval.

[Русская версия](README.ru.md) · [Roadmap](ROADMAP.md) · [Contributing](CONTRIBUTING.md)

## Current state — LLM Fundamentals

Stages **01.1–01.6 are complete**. The **01.7 — Baseline Benchmark** measurements and offline analysis are complete on the research branch (Issue #15); final local/CI acceptance and merge must be confirmed. Last previously confirmed merge: PR #14 (Issue #13), `8180f3feaee7732456f4be487ce354bf3d111a5a`.

- ASP.NET Core Web API on `net9.0` with classic Swagger UI in Development.
- Four text-generation endpoints: single-message and stateless conversation, each with buffered JSON and streamed SSE responses.
- Validated request contracts, optional generation options and server-side Ollama context configuration.
- A composable `IChatClient` pipeline: operation deadline, cancellation, bounded buffered retry, typed provider failure mapping and response validation.
- Stable HTTP ProblemDetails and terminal SSE error contracts; no automatic retry for streaming operations.
- Local CPU inference with `qwen2.5:3b`; the API and Ollama ran on the same PC in the latest research. A separate LAN inference host is also supported through configuration.
- Deterministic unit, HTTP integration and provider-transport tests; a separate controlled HTTP fault server for experiments. Automated tests do not require live Ollama.
- GitHub Actions CI and PowerShell issue/branch/commit/PR automation; no deployment pipeline.

| Verified checkpoint | Result |
|---|---:|
| Automated tests at 01.6 acceptance | 345 passed |
| Additional tests during Reliability | 162 |
| Repeated reliability regression | 84/84 executions passed |
| Streaming study | 36 requests, 9 measured pairs |
| Fault injection study | 49/49 contract checks passed, 14 reports |
| Baseline benchmark | 230 main requests, 125 measurements, 40/40 comparable application pairs |

Negative fault injection cases pass when the expected failure contract is observed, not necessarily when HTTP 200 is returned. These are historical local acceptance results, not a live CI status, a code coverage percentage or a production SLA.

> **Framework support:** .NET 9 is retained temporarily as an unsupported baseline after November 10, 2026. Migration to .NET 10 LTS remains an open P0 task (`00.5` in the roadmap). The lab is not a production-ready agent platform.

## Documentation and research

| Topic | English | Russian |
|---|---|---|
| Roadmap | [Detailed plan](ROADMAP.md) | [Overview](ROADMAP.ru.md) |
| Generation options | [Research](docs/research/01-generation-options/README.md) | [Research](docs/research/01-generation-options/README.ru.md) |
| LLM mental models | [Notes](docs/research/01-generation-options/mental-models.md) | [Notes](docs/research/01-generation-options/mental-models.ru.md) |
| Streaming | [Research](docs/research/02-streaming/README.md) | [Research](docs/research/02-streaming/README.ru.md) |
| Reliability | [Research](docs/research/03-reliability/README.md) | [Research](docs/research/03-reliability/README.ru.md) |
| Reliability experiments | [Reproduction](docs/research/03-reliability/reproduction.md) | [Reproduction](docs/research/03-reliability/reproduction.ru.md) |
| Baseline benchmark | [Research](docs/research/04-baseline-benchmark/README.md) | [Research](docs/research/04-baseline-benchmark/README.ru.md) |
| Benchmark reproduction | [Guide](docs/research/04-baseline-benchmark/reproduction.md) | [Guide](docs/research/04-baseline-benchmark/reproduction.ru.md) |
| Reliability engineering | [Cheatsheet](docs/cheatsheets/reliability-cheatsheet.md) | [Cheatsheet](docs/cheatsheets/reliability-cheatsheet.ru.md) |
| Repository automation | [Workflow](scripts/github/README.md) | [Workflow](scripts/github/README.ru.md) |

See also [contribution rules](CONTRIBUTING.md) and the [reliability evidence manifest](docs/research/03-reliability/evidence/manifest.json). Historical research reports preserve their original experimental context; current application behavior is described here and in the source.

## Technology

- ASP.NET Core Web API
- Microsoft.Extensions.AI 10.8.0 / `IChatClient`
- Ollama / OllamaSharp 5.5.3
- Swashbuckle.AspNetCore 9.0.6
- xUnit v3 4.0.4 / Microsoft Testing Platform
- PowerShell 7.4+, GitHub CLI, GitHub Actions
- k6, PowerShell measurement harnesses and a .NET HTTP fault server

## Getting started

Use the .NET 10 SDK for the native Microsoft Testing Platform runner (`global.json`), plus .NET 9 runtime/targeting support for all three projects. CI installs both SDKs. Install PowerShell 7.4+ to use the workflow and reliability experiment scripts. For live requests, install Ollama and make `qwen2.5:3b` available (`ollama pull qwen2.5:3b` if missing). Do not start a second Ollama listener if one is already running.

```powershell
dotnet --info
dotnet restore AgenticAI.sln
dotnet build AgenticAI.sln --configuration Release --no-restore
dotnet test --solution AgenticAI.sln --configuration Release --no-build --no-restore

# Start Ollama first for live chat requests:
ollama list
ollama ps
dotnet run --project src/AgenticAI.Api
```

Development launch profile: `https://localhost:5005/swagger` (trust the local development HTTPS certificate with `dotnet dev-certs https --trust` on Windows if needed). Swagger is enabled only in Development. The Production-named local fault injection setup uses HTTP loopback port 5006; see the reproduction guide.

Health check: `GET /api/health`. This confirms that the API responds, not that Ollama or the selected model is ready. Automated tests use test doubles rather than the live model.

## Chat API

All four chat endpoints use POST and support the same optional generation options.

| Path | Request | Successful response |
|---|---|---|
| `/api/chat` | `message`, optional `options` | JSON `response` |
| `/api/chat/conversation` | `messages`, optional `options` | JSON `response` |
| `/api/chat/stream` | `message`, optional `options` | SSE |
| `/api/chat/conversation/stream` | `messages`, optional `options` | SSE |

The buffered single-message contract from 01.2 remains supported.

### Request

```json
{
  "message": "What is an AI agent?"
}
```

### Successful response (`200 OK`)

```json
{
  "response": "An AI agent is..."
}
```

An empty, null, or whitespace-only `message` is rejected with `400 Bad Request` and an ASP.NET Core `ValidationProblemDetails` response.

Try the endpoint from PowerShell after starting the API and making sure the configured Ollama host and model are available:

```powershell
$payload = @{ message = "What is an AI agent?" } | ConvertTo-Json

Invoke-RestMethod `
    -Uri "https://localhost:5005/api/chat" `
    -Method Post `
    -ContentType "application/json" `
    -Body $payload
```

The automated suite uses `FakeChatClient` for application/HTTP tests and scripted provider transports for infrastructure and full-pipeline regression. A live smoke test requires the configured Ollama endpoint and model to be reachable. Provider failure handling is implemented in 01.6 (see below).


### Conversation API (01.3) — `POST /api/chat/conversation`

Send the entire relevant history in order, followed by the current user message:

```json
{
  "messages": [
    { "role": "system", "content": "Answer briefly in English." },
    { "role": "user", "content": "My favorite language is C#." },
    { "role": "assistant", "content": "C# is a great language." },
    { "role": "user", "content": "What is my favorite language?" }
  ]
}
```

Illustrative successful response (`200 OK`):

```json
{
  "response": "Your favorite language is C#."
}
```

| Contract rule | Requirement |
|---|---|
| `messages` | Required; 1–20 non-null messages |
| `role` | Exact lowercase `system`, `user`, or `assistant` |
| `content` | Required, non-whitespace; at most 4,000 UTF-16 code units per message |
| Total content length | At most 8,000 UTF-16 code units |
| System message | Optional; at most one, in the first position |
| Final message | Must have the `user` role |

Invalid requests return `400 Bad Request` with `ValidationProblemDetails` before the provider is invoked. Strict alternation of user/assistant messages is not required by the API. These fixed character-based limits are educational API rules, not a token budget or a guarantee that the model context window will fit the input.

**Design decisions:**

- The API is stateless: the caller supplies the history, including any previous assistant responses. No conversation ID, server-side history, or persistent memory is implemented.
- Message order carries semantic meaning. The API validates it and preserves it rather than silently rearranging or repairing the history.
- `ConversationMessageDto` maps to the application `ConversationMessage`/`ConversationRole`, which maps to `Microsoft.Extensions.AI.ChatMessage`/`ChatRole`. Both buffered endpoints use the same service implementation and return `ChatResponseDto`; streaming endpoints reuse the request contracts.
- The entire history is forwarded in one logical chat operation with cancellation propagated. The bounded buffered retry policy may issue additional provider calls. Tool calling is deferred to Stage 03.
- Client-provided system instructions and synthetic assistant messages are supported for laboratory experiments, not trusted as server authorization or evidence of earlier model output. In a production agent, the server should control privileged instructions, trusted context, and tool permissions.
- Context augmentation can improve answers without retraining the model; it does not guarantee factual accuracy or persist knowledge between requests. The live RAG explanation experiment is a qualitative observation, not an automated evaluation or a RAG implementation.

### Generation options (01.4)

All four chat endpoints accept an optional `options` object. Single-message example:

```json
{
  "message": "Suggest five names for a document assistant.",
  "options": {
    "temperature": 0.8,
    "topP": 0.9,
    "topK": 40,
    "maxOutputTokens": 128,
    "seed": 42
  }
}
```

| Field | Inclusive range |
|---|---|
| `temperature` | 0–2 |
| `topP` | 0.01–1 |
| `topK` | 1–100 |
| `maxOutputTokens` | 1–1024 |
| `seed` | 0–2147483647 |

All fields are optional. Missing `options`, `null` or `{}` apply no caller overrides; explicit zero for `temperature` and `seed` is preserved. Invalid parameters return HTTP 400. These are educational API limits, not the complete set of Ollama capabilities.

`GenerationOptionsDto` maps to the provider-independent application `GenerationOptions`, then to Microsoft.Extensions.AI `ChatOptions`. Calls have independent options. Context length is configured with `AI:Ollama:ContextLength` (default 4096, allowed 1024–32768), validated at startup and mapped by the provider adapter to `num_ctx`. It is not a request option; the configuration range does not imply every model supports every value.

**Research:** [Generation Options — EN](docs/research/01-generation-options/README.md) | [RU](docs/research/01-generation-options/README.ru.md). Includes reproducibility, cache diagnostics, prompt optimization, k6 evidence, formal evaluation and mental models. Qwen2.5:3b generation-option experiments are documented; the separate [01.7 benchmark](docs/research/04-baseline-benchmark/README.md) compares it with Qwen3.5:9b.

### Streaming (01.5)

The streaming endpoints accept the same request bodies as their buffered counterparts. The service returns incremental text through `IAsyncEnumerable<string>`; the API writes `text/event-stream; charset=utf-8` frames and flushes each event. No server-side conversation storage is added.

Illustrative successful stream (blank lines delimit events):

```text
event: delta
data: {"text":"RAG "}

event: delta
data: {"text":"retrieves context."}

event: completed
data: {}
```

Read it with a streaming-aware HTTP client, for example on Windows with PowerShell 7 and curl:

```powershell
$requestPath = Join-Path $env:TEMP ('chat-' + [guid]::NewGuid().ToString('N') + '.json')
try {
    '{"message":"Explain RAG in two short sentences.","options":{"temperature":0,"maxOutputTokens":128}}' |
        Set-Content -LiteralPath $requestPath -Encoding utf8
    curl.exe --silent --show-error --no-buffer `
        --header 'Content-Type: application/json' `
        --header 'Accept: text/event-stream' `
        --data-binary "@$requestPath" `
        'https://localhost:5005/api/chat/stream'
} finally {
    Remove-Item -LiteralPath $requestPath -ErrorAction SilentlyContinue
}
```

A delta is a delivered text fragment, not necessarily a model token. Preserve its whitespace when reconstructing text. Success requires `completed`; an unexpected EOF, local cancellation or terminal `error` is not successful completion. Do not rely on HTTP 200 alone. Browser `EventSource` is not a direct fit for these POST endpoints; use a streaming POST client.

[Streaming research](docs/research/02-streaming/README.md): 9 measured pairs had identical response text in the tested configuration. The main-series first-text wait was about 99% shorter, while total elapsed time was of similar magnitude (slightly longer streaming means). This is client-observed TTFC, not model TTFT or tokens/s, and does not establish a general performance guarantee.

### Reliability (01.6)

Request validation happens before contacting the provider. Known provider failures are translated into application exceptions; before the HTTP response starts, `IExceptionHandler` returns ProblemDetails with `code` and `traceId`.

| Error code | HTTP before response starts |
|---|---:|
| `provider_unavailable` | 503 |
| `model_unavailable` | 503 |
| `provider_overloaded` | 503 |
| `provider_timeout` | 504 |
| `invalid_provider_response` | 502 |
| `provider_error` | 502 |
| `internal_error` | 500 |

Invalid HTTP request contracts use 400 `ValidationProblemDetails`. If streaming has already started, the HTTP status cannot be changed; instead, a terminal SSE error is sent if the connection is still writable:

```text
event: error
data: {"code":"provider_timeout","message":"LLM generation timed out.","traceId":"..."}
```

There is no `completed` event after this error. A disconnected client may receive no terminal event. Public error payloads avoid internal exception details in the tested cases; server-log sanitization is separate future work.

The deadline wraps all attempts and retry delays within the `IChatClient` operation. The connection timeout is independent. Cancellation propagates to the provider transport; exact real inference stop time was not established. Buffered retry is limited to direct Ollama HTTP 503 or a confirmed connection-refused failure. No automatic retry for 429, timeout, caller cancellation, invalid responses, missing models, unknown transport errors or streaming. See the [research report](docs/research/03-reliability/README.md) for limitations.

## Architecture

This is a single application project with logical layers and a separate test/experiment boundary, not a distributed agent system. Application logic depends on the `IChatClient` abstraction; Ollama wire behavior and failure classification remain in infrastructure.

```text
HTTP Controller / ProblemDetails / SSE
    -> IChatService / ChatService
    -> IChatClient (singleton)
       -> TimeoutChatClient
       -> RetryChatClient (OllamaRetryPolicy)
       -> ConfigureOptions (num_ctx)
       -> OllamaExceptionMappingChatClient
       -> OllamaResponseValidationChatClient
       -> OllamaApiClient (+ JSON converter)
       -> HttpClient
       -> OllamaErrorResponseHandler
       -> SocketsHttpHandler
       -> Ollama
```

`IChatService` is scoped; the configured chat pipeline and keyed HTTP transport are singletons managed by DI. The timeout decorator owns the operation deadline; the retry decorator does not create an independent budget for each attempt. The application validates that text is nonempty and the provider adapter validates stream completion. See source for exact lifetime/disposal semantics.

```text
src/AgenticAI.Api/
  Application/Chat/         service, messages, options, typed LLM exceptions
  Contracts/Chat/           HTTP DTOs and limits
  Controllers/              health and chat endpoints
  DI/                       validated options and provider registration
  ErrorHandling/            HTTP error catalog and handlers
  Infrastructure/Ollama/    provider mapping, wire validation, transport
  Infrastructure/Reliability/  deadline and retry decorators
  Options/                  server configuration
tests/AgenticAI.Api.Tests/  unit, integration, transport and regression tests
tests/experiments/          streaming/reliability/cancellation + OllamaFaultServer
tests/k6/                   generation options experiments
scripts/github/             repository workflow automation
docs/research/              research, reproduction, raw and derived evidence
docs/cheatsheets/            reusable engineering notes
```

## Verification

- Unit and HTTP integration tests use `FakeChatClient` to isolate application logic and API contracts.
- Scripted `HttpMessageHandler` and stalling response streams validate the actual Ollama adapter, cancellation, protocol errors, retries and resource disposal.
- `ReliabilityApiFactory` replaces the keyed provider transport, preserving the real application DI pipeline. Its 28-case regression was repeated three times.
- External fault injection uses `tests/experiments/OllamaFaultServer` as a separate loopback HTTP service, plus PowerShell harnesses and real Ollama experiments. It is not a runtime dependency of the API.

Historical evidence is preserved separately from new runs. The 14 raw Reliability reports must retain their exact bytes (including original CRLF); the evidence-local `.gitattributes` disables text conversion for `reliability-*.json` to keep the manifest SHA256 reproducible across Git checkouts.

### Testing conventions

Use AAA (Arrange–Act–Assert). Keep simple theories with up to five short cases as `InlineData`. Move bulky or complex cases into feature-specific `TestData` classes using typed `TheoryData` and `ClassData` (for example, `TestData/Chat/InvalidConversationRequestData.cs`). Use `MemberData` where a member is a better fit for generated data. Keep inputs explicit and deterministic. Use `TestContext.Current.CancellationToken` for ordinary test cancellation; explicitly independent bounded cleanup may use a separate token. Live model quality is a separate evaluation concern.

## Developer workstation setup

The following setup is intended for Windows development machines.

### PowerShell 7

Install the current stable PowerShell 7 release with WinGet:

```powershell
winget install --id Microsoft.PowerShell --exact --source winget
```

Close and reopen Windows Terminal, then start PowerShell 7:

```powershell
pwsh
$PSVersionTable
```

Verify that `PSEdition` is `Core` and `PSVersion` is `7.x`. Windows PowerShell 5.1 remains installed side by side; use `pwsh` to start PowerShell 7 and `powershell.exe` to start Windows PowerShell 5.1.

### GitHub CLI

Install GitHub CLI:

```powershell
winget install --id GitHub.cli --exact --source winget
```

Close and reopen the terminal, then verify the installation and authenticate:

```powershell
gh --version
gh auth login
```

In the interactive prompts, select `GitHub.com`, `HTTPS`, and `Login with a web browser`. After browser authentication, verify the GitHub CLI session. On Windows, keep Git Credential Manager as the Git HTTPS credential helper when it is already configured:

```powershell
gh auth status
git config --show-origin --get-all credential.helper
```

`gh` authentication and Git HTTPS credentials are separate concerns. Do not run `gh auth setup-git` merely to make the workflow scripts work; it can change an existing Git credential-helper configuration. Run this from the repository root to verify the remote repository:

```powershell
gh repo view --json nameWithOwner,url,isPrivate
```

The repository should be `dotnet-agentic-ai-lab` and `isPrivate` should be `true`.

### PowerShell execution policy

Inspect execution policies and their scopes:

```powershell
Get-ExecutionPolicy -List
```

For a trusted repository script blocked by the local execution policy, allow script execution **only in the current PowerShell process**:

```powershell
Set-ExecutionPolicy `
    -Scope Process `
    -ExecutionPolicy Bypass `
    -Force
```

This setting is discarded when the PowerShell window is closed. Run the command again in a new session when needed.

If a trusted script downloaded from the Internet is marked as blocked, unblock only that specific file:

```powershell
Unblock-File -Path .\scripts\github\Initialize-GitHubMetadata.ps1
```

`Unblock-File` removes the file's Internet zone marker; it does not change the execution policy. Use it only for files from sources you trust.

Do not set `Unrestricted` or `Bypass` globally (`CurrentUser` or `LocalMachine`) just to run project scripts. If `MachinePolicy` or `UserPolicy` is configured by Group Policy, it takes precedence; follow your organization's policy.

Preview GitHub metadata changes before applying them:

```powershell
.\scripts\github\Initialize-GitHubMetadata.ps1 -WhatIf
```

After reviewing the proposed changes, run the script without `-WhatIf`:

```powershell
.\scripts\github\Initialize-GitHubMetadata.ps1
```

## Local AI infrastructure and configuration

The default configuration supports running the API and Ollama on the same PC. For a separate inference host, use a reachable LAN endpoint instead of loopback. `appsettings.json` contains non-secret server configuration:

```json
{
  "AI": {
    "Ollama": {
      "Endpoint": "http://127.0.0.1:11434",
      "Model": "qwen2.5:3b",
      "ContextLength": 4096
    },
    "Reliability": {
      "RequestTimeoutSeconds": 180,
      "ConnectTimeoutSeconds": 5,
      "MaxRetries": 1,
      "RetryDelayMilliseconds": 250
    }
  }
}
```

| Setting | Default | Inclusive range |
|---|---:|---:|
| `AI:Ollama:ContextLength` | 4096 | 1024–32768 |
| `AI:Reliability:RequestTimeoutSeconds` | 180 | 1–900 |
| `AI:Reliability:ConnectTimeoutSeconds` | 5 | 1–60 |
| `AI:Reliability:MaxRetries` | 1 | 0–2 |
| `AI:Reliability:RetryDelayMilliseconds` | 250 | 1–5000 |

`ConnectTimeoutSeconds` must not exceed `RequestTimeoutSeconds`. Endpoint must be an absolute HTTP/HTTPS URL; model must be nonempty. Both configuration sections are validated at startup. `HttpClient.Timeout` is disabled; the operation deadline is cooperative and is not an exact full HTTP-response time limit.

Override values before starting the API, e.g.:

```powershell
$env:AI__Ollama__Endpoint = 'http://127.0.0.1:11434'
$env:AI__Ollama__Model = 'qwen2.5:3b'
$env:AI__Ollama__ContextLength = '4096'
$env:AI__Reliability__RequestTimeoutSeconds = '180'
$env:AI__Reliability__ConnectTimeoutSeconds = '5'
$env:AI__Reliability__MaxRetries = '1'
$env:AI__Reliability__RetryDelayMilliseconds = '250'
```

Restart the application when changing the registered provider/model or reliability configuration. Do not assume experiment label arguments reconfigure the running server. For a LAN host, replace the endpoint with a reachable address and restrict the listener/network access to trusted clients. Keep the fault server on loopback. Keep credentials in User Secrets or the appropriate secret store; never commit them or model binaries.

Historical research setup: Windows, Ryzen 5 5600, 32 GB RAM, CPU inference, Ollama 0.40.3 and `qwen2.5:3b` (model ID `357c53fb659c`, context 4096 for the measured reliability series). The current runner must be checked independently (`ollama --version`, `ollama list`, `ollama ps`). The later [01.7 benchmark](docs/research/04-baseline-benchmark/README.md) used Ollama 0.40.26 for all primary measurements and compared Qwen2.5:3b with Qwen3.5:9b (thinking on/off).

## Repository workflow

`main` is the stable release branch; `develop` integrates completed work. Roadmap implementation normally uses an Issue-linked branch and a squash PR into `develop`; close the Issue after merge if the target is not the default branch. See [Contributing](CONTRIBUTING.md).

Run the existing [PowerShell workflow](scripts/github/README.md) from the root of the repository, using an authenticated `pwsh` session. `Start-RoadmapStage.ps1` prepares the stage; `New-StageCommit.ps1` validates and commits explicitly staged files; `Publish-RoadmapStage.ps1` pushes and creates/reuses a Draft PR; `Complete-RoadmapStage.ps1` runs local/remote gates and requests merge confirmation. `Get-RoadmapStageStatus.ps1` reads actual Issue/PR state, including from `develop` with an issue number.

These scripts do not bypass CI, branch rules or review. `New-StageCommit.ps1` requires an open Issue and its work branch; it is not the generic direct-documentation commit command.

## CI

GitHub Actions runs restore, build, and tests for pushes and Pull Requests targeting `main` and `develop`. A separate workflow validates Pull Request titles against Conventional Commits. There is intentionally no deployment workflow.

## Next steps

- **01.7 — Baseline Benchmark**: [report and reproducible analysis](docs/research/04-baseline-benchmark/README.md) completed; confirm local/CI acceptance, PR merge and Issue #15 closure.
- **00.5 — .NET 10 LTS migration** remains P0. Keep it a separately verified change; record the framework/runtime revision in all benchmark runs and do not silently mix baselines.
- **02 — Structured Output and Classification**, then tools, agents, workflows and retrieval. These are planned capabilities, not implemented functionality.

The [roadmap retrospective and technical debt](ROADMAP.md#retrospective-after-017) summarize the remaining engineering work.
