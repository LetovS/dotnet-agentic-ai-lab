# Agentic AI Lab

A .NET 9 laboratory for building local AI agents, intelligent workflows, and knowledge-grounded applications.

## Current scope

- ASP.NET Core Web API on .NET 9.
- Classic Swagger UI powered by Swashbuckle.AspNetCore.
- Health endpoint for local smoke tests.
- Integration tests for the API and Swagger document.
- GitHub Actions CI for restore, build, and test.

## Technology stack

- .NET 9
- ASP.NET Core Web API
- Swashbuckle.AspNetCore
- xUnit v3
- GitHub Actions

## Getting started

Requirements: .NET 9 SDK.

```powershell
dotnet --info
dotnet restore AgenticAI.sln
dotnet build AgenticAI.sln
dotnet test AgenticAI.sln
dotnet run --project src/AgenticAI.Api
```

Open Swagger UI at `https://localhost:7268/swagger`.

Health check: `GET /api/health`.

## Local AI infrastructure

The inference host is a separate machine running Ollama. Provider integration and model configuration will be added in a dedicated implementation step. Do not commit model files, private datasets, API keys, or local credentials.

## Branches

- `main` — stable milestones.
- `develop` — active integration branch.
- `feature/*` — isolated implementation work.

## CI

GitHub Actions runs restore, build, and tests for pushes and pull requests targeting `main` and `develop`. There is intentionally no deployment workflow.

## Roadmap

See `README.ru.md` for the working roadmap and project notes. Detailed architecture documentation will be added as the project evolves.
