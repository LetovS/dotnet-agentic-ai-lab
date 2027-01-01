# Agentic AI Lab

A .NET laboratory for building local LLM applications, AI agents, intelligent workflows, RAG, and knowledge-graph-based retrieval.

## Current state

- ASP.NET Core Web API, currently targeting `net9.0` as a temporary compatibility baseline for the current IDE/tooling baseline.
- Classic Swagger UI powered by Swashbuckle.AspNetCore.
- `POST /api/chat` accepts one user message and returns the generated text through `IChatService` and the provider-independent `IChatClient` abstraction.
- `POST /api/chat/conversation` accepts an ordered message history with `system`, `user`, and `assistant` roles; the API is stateless and preserves the supplied order.
- ASP.NET Core `[ApiController]` validation rejects invalid messages and conversation histories with HTTP 400.
- Live single-message and multi-turn requests have been verified with `qwen2.5:3b`; the observed output quality varies.
- Both chat endpoints support optional generation controls; provider context length is configured separately.
- Unit and API integration tests cover DTO validation, `ChatService`, the HTTP contract, and Swagger. Tests use `FakeChatClient` and do not require a running Ollama instance.
- Ollama inference is hosted on a separate PC; `qwen2.5:3b` has been verified in CPU-only mode.
- `IChatClient` is registered through `OllamaSharp` (`OllamaApiClient`); the Ollama endpoint and model are loaded from `AI:Ollama` configuration and validated at startup.

> **Framework support:** .NET 9 reached end of support on November 10, 2026. The project must move to .NET 10 LTS before it becomes a long-lived or public portfolio artifact. The migration is tracked as Roadmap `00.5`.

## Documentation

- [Roadmap](ROADMAP.md) | [Russian roadmap](ROADMAP.ru.md)
- [Generation options research](docs/research/01-generation-options/README.md) | [Russian report](docs/research/01-generation-options/README.ru.md)
- [Contributing and development workflow](CONTRIBUTING.md)
- [Russian README](README.ru.md)

## Technology

- ASP.NET Core Web API
- Microsoft.Extensions.AI / `IChatClient`
- Ollama / OllamaSharp
- Swashbuckle.AspNetCore
- xUnit v3
- GitHub Actions

## Getting started

Requirements: projects temporarily target `net9.0`; use the .NET 10 SDK with Microsoft Testing Platform (`global.json`) and a compatible .NET 9 runtime for execution. See Roadmap `00.5` for the .NET 10 LTS migration.

```powershell
dotnet restore AgenticAI.sln
dotnet build AgenticAI.sln --configuration Release
dotnet test --solution AgenticAI.sln --configuration Release
dotnet run --project src/AgenticAI.Api
```

Open Swagger UI at `https://localhost:5005/swagger`.

Health check: `GET /api/health`.

## Chat API

The non-streaming single-message endpoint is available at `POST /api/chat`. It remains backward compatible with stage 01.2.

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

Automated unit and integration tests replace `IChatClient` with `FakeChatClient`; they validate application and HTTP behavior without starting Ollama. A live provider smoke test requires the configured Ollama endpoint and model to be reachable. Standardized provider-failure handling is tracked separately in Roadmap `01.6`.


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
- `ConversationMessageDto` maps to the application `ConversationMessage`/`ConversationRole`, which maps to `Microsoft.Extensions.AI.ChatMessage`/`ChatRole`. Both endpoints use the same service implementation and return `ChatResponseDto`.
- The entire history is forwarded in one `IChatClient.GetResponseAsync` call, with cancellation propagated. Tool calling is deferred to Stage 03.
- Client-provided system instructions and synthetic assistant messages are supported for laboratory experiments, not trusted as server authorization or evidence of earlier model output. In a production agent, the server should control privileged instructions, trusted context, and tool permissions.
- Context augmentation can improve answers without retraining the model; it does not guarantee factual accuracy or persist knowledge between requests. The live RAG explanation experiment is a qualitative observation, not an automated evaluation or a RAG implementation.

### Generation options (01.4)

Both endpoints (`POST /api/chat` and `POST /api/chat/conversation`) accept an optional `options` object. Single-message example:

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

**Research:** [Generation Options — EN](docs/research/01-generation-options/README.md) | [RU](docs/research/01-generation-options/README.ru.md). Includes reproducibility, cache diagnostics, prompt optimization, k6 evidence, formal evaluation and mental models. Qwen2.5:3b experiments are documented; comparison with Qwen3.5:9b moves to 01.7.

### Testing conventions

Use AAA (Arrange–Act–Assert). Keep simple theories with up to five short cases as `InlineData`. Move bulky or complex cases into feature-specific `TestData` classes using typed `TheoryData` and `ClassData` (for example, `TestData/Chat/InvalidConversationRequestData.cs`). Use `MemberData` where a member is a better fit for generated data. Keep inputs explicit and deterministic. Automated tests use `FakeChatClient`; live model quality is a separate evaluation concern.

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

In the interactive prompts, select `GitHub.com`, `HTTPS`, and `Login with a web browser`. After browser authentication, configure Git to use GitHub CLI credentials and verify the session:

```powershell
gh auth setup-git
gh auth status
```

Run this from the repository root to verify the remote repository:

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

## Local AI infrastructure

The inference host may be a separate machine running Ollama. Provider settings live under `AI:Ollama` in `appsettings.json`:

```json
{
  "AI": {
    "Ollama": {
      "Endpoint": "http://127.0.0.1:11434",
      "Model": "qwen2.5:3b",
      "ContextLength": 4096
    }
  }
}
```

Override machine-specific values with environment variables when the API and Ollama run on different computers:

```powershell
$env:AI__Ollama__Endpoint = "http://<inference-host>:11434"
$env:AI__Ollama__Model = "qwen2.5:3b"
$env:AI__Ollama__ContextLength = "4096"
```

The endpoint must be an absolute HTTP or HTTPS URL; configuration is validated at application startup. Do not hard-code machine-specific addresses in application logic. Keep credentials in ASP.NET Core User Secrets and never commit credentials, private datasets, or model binaries.

## Branches

- `main` — stable milestones.
- `develop` — integration branch.
- `feat/*`, `fix/*`, `docs/*`, etc. — short-lived work branches, linked to the corresponding Issue where applicable (`gh issue develop <issue> --base develop --name <branch> --checkout`). Merge feature PRs into `develop`; close the Issue manually when the PR targets a non-default branch.

## CI

GitHub Actions runs restore, build, and tests for pushes and Pull Requests targeting `main` and `develop`. A separate workflow validates Pull Request titles against Conventional Commits. There is intentionally no deployment workflow.
