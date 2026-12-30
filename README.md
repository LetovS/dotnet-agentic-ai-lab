# Agentic AI Lab

A .NET laboratory for building local LLM applications, AI agents, intelligent workflows, RAG, and knowledge-graph-based retrieval.

## Current state

- ASP.NET Core Web API, currently targeting `net9.0` as a temporary compatibility baseline for the current IDE/tooling baseline.
- Classic Swagger UI powered by Swashbuckle.AspNetCore.
- Health endpoint and initial API integration tests.
- Ollama inference on a separate PC; `qwen2.5:3b` has been verified in CPU-only mode.
- The original PoC successfully connected through `IChatClient` and `OllamaApiClient`; migration into this repository is tracked in the roadmap.

> **Framework support:** .NET 9 reached end of support on November 10, 2026. The project must move to .NET 10 LTS before it becomes a long-lived or public portfolio artifact. The migration is tracked as Roadmap `00.5`.

## Documentation

- [Roadmap](ROADMAP.md) | [Russian roadmap](ROADMAP.ru.md)
- [Contributing and development workflow](CONTRIBUTING.md)
- [Russian README](README.ru.md)

## Technology

- ASP.NET Core Web API
- Microsoft.Extensions.AI / `IChatClient` (planned migration from PoC)
- Ollama / OllamaSharp (planned migration from PoC)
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

## Local AI infrastructure

The inference host is a separate machine running Ollama. Do not hard-code local addresses in application logic. Keep non-secret settings in configuration and local credentials in ASP.NET Core User Secrets. Never commit credentials, private datasets, or model binaries.

## Branches

- `main` — stable milestones.
- `develop` — integration branch.
- `feat/*`, `fix/*`, `docs/*`, etc. — short-lived work branches.

## CI

GitHub Actions runs restore, build, and tests for pushes and Pull Requests targeting `main` and `develop`. A separate workflow validates Pull Request titles against Conventional Commits. There is intentionally no deployment workflow.
