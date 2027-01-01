# Agentic AI Lab

A .NET laboratory for building local LLM applications, AI agents, intelligent workflows, RAG, and knowledge-graph-based retrieval.

## Current state

- ASP.NET Core Web API, currently targeting `net9.0` as a temporary compatibility baseline for the current IDE/tooling baseline.
- Classic Swagger UI powered by Swashbuckle.AspNetCore.
- `POST /api/chat` accepts one user message and returns the generated text through `IChatService` and the provider-independent `IChatClient` abstraction.
- ASP.NET Core `[ApiController]` validation rejects empty or whitespace-only messages with HTTP 400.
- Unit and API integration tests cover DTO validation, `ChatService`, the HTTP contract, and Swagger. Tests use `FakeChatClient` and do not require a running Ollama instance.
- Ollama inference is hosted on a separate PC; `qwen2.5:3b` has been verified in CPU-only mode.
- `IChatClient` is registered through `OllamaSharp` (`OllamaApiClient`); the Ollama endpoint and model are loaded from `AI:Ollama` configuration and validated at startup.

> **Framework support:** .NET 9 reached end of support on November 10, 2026. The project must move to .NET 10 LTS before it becomes a long-lived or public portfolio artifact. The migration is tracked as Roadmap `00.5`.

## Documentation

- [Roadmap](ROADMAP.md) | [Russian roadmap](ROADMAP.ru.md)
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

Requirements: .NET 9 SDK for the current temporary target. See Roadmap `00.5` for the .NET 10 LTS migration.

```powershell
dotnet restore AgenticAI.sln
dotnet build AgenticAI.sln --configuration Release
dotnet test AgenticAI.sln --configuration Release
dotnet run --project src/AgenticAI.Api
```

Open Swagger UI at `https://localhost:5005/swagger`.

Health check: `GET /api/health`.

## Chat API

The first synchronous chat endpoint is available at `POST /api/chat`.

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
      "Model": "qwen2.5:3b"
    }
  }
}
```

Override machine-specific values with environment variables when the API and Ollama run on different computers:

```powershell
$env:AI__Ollama__Endpoint = "http://<inference-host>:11434"
$env:AI__Ollama__Model = "qwen2.5:3b"
```

The endpoint must be an absolute HTTP or HTTPS URL; configuration is validated at application startup. Do not hard-code machine-specific addresses in application logic. Keep credentials in ASP.NET Core User Secrets and never commit credentials, private datasets, or model binaries.

## Branches

- `main` — stable milestones.
- `develop` — integration branch.
- `feat/*`, `fix/*`, `docs/*`, etc. — short-lived work branches.

## CI

GitHub Actions runs restore, build, and tests for pushes and Pull Requests targeting `main` and `develop`. A separate workflow validates Pull Request titles against Conventional Commits. There is intentionally no deployment workflow.
