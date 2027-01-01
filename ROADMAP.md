# Agentic AI Lab — Roadmap

> The roadmap is the product-level plan. GitHub Issues track actionable work; Pull Requests deliver and validate it.

- Russian overview: [ROADMAP.ru.md](ROADMAP.ru.md)
- Contribution rules: [CONTRIBUTING.md](CONTRIBUTING.md)
- Conventional Commits: [specification](https://www.conventionalcommits.org/en/v1.0.0/)

## Project goal

Build a practical .NET laboratory for local LLM applications, AI agents, deterministic workflows, RAG, knowledge-graph-based retrieval, and the engineering practices needed to evaluate and operate these systems.

The project is educational and portfolio-oriented. It is API-first, uses local Ollama inference during early stages, and intentionally has no deployment pipeline at the current stage.

## Planning rules

1. Roadmap IDs (for example, `01.2`) are stable identifiers. They are not GitHub issue numbers.
2. Create a GitHub Issue when a task is ready to be implemented or researched. Do not create Issues for every distant roadmap item in advance; this keeps the tracker actionable.
3. One Issue should describe one independently verifiable outcome. Split a substage further only when it has separate acceptance criteria or can be delivered independently.
4. Assign each Issue a Roadmap ID, a type label, an area label, a priority, and a milestone.
5. Implement work on a short-lived branch from `develop`, preferably linked to its Issue via `gh issue develop`; merge feature PRs into `develop`. Close Issues manually after merge when `develop` is not the default branch. Merge `develop` into `main` through a release PR.
6. Every PR must pass CI. Tests follow Arrange–Act–Assert (AAA). Keep up to five simple theory cases inline; move bulky or complex data to feature-specific typed `TheoryData`/`ClassData` in `TestData`, or use `MemberData` when appropriate.
7. Keep this file as the high-level source of truth. Update checkboxes when a milestone or substage is completed; link the corresponding Issue in the task text when it exists.

## Status legend

- `[x]` Completed and verified.
- `[ ]` Planned or not yet verified.
- `P0` Immediate priority / blocker.
- `P1` High priority for the current milestone.
- `P2` Normal planned work.

## Current baseline

| Area | Current state |
|---|---|
| API | ASP.NET Core Web API on `net9.0`; non-streaming `POST /api/chat` and stateless `POST /api/chat/conversation` are implemented |
| API documentation | Classic Swagger UI via Swashbuckle; Chat API request/response schemas are exposed |
| Tests | xUnit v3; AAA; unit and `WebApplicationFactory` integration tests; provider isolated with `FakeChatClient` |
| Local inference | Ollama on a separate PC; `qwen2.5:3b` verified in CPU-only mode; live single-message and multi-turn responses observed; runtime context 4,096 tokens in the tested setup |
| AI abstraction | `IChatClient` is registered through `OllamaSharp`; endpoint and model are loaded from validated `AI:Ollama` configuration |
| Coding style | `.editorconfig`: no primary constructors, private `_camelCase` fields, uppercase constants |
| Secrets | Local credentials belong in ASP.NET Core User Secrets; never commit secrets |
| Branches | `main` for stable milestones, `develop` for integration |
| Delivery | CI only; no deployment pipeline |

> **Framework support warning:** `.NET 9` reached end of support on November 10, 2026. It is retained temporarily for the current IDE/tooling baseline. Before the project is used as a long-lived or public portfolio artifact, move to `.NET 10 LTS` and a compatible IDE (Visual Studio 2026 18.0 or later). See the [official .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy) and [Visual Studio/.NET compatibility table](https://learn.microsoft.com/en-us/dotnet/articles/core/windows-prerequisites).

---

## Stage 00 — Project Foundation

**Goal:** establish a reproducible development environment and a disciplined repository workflow.

- [x] **00.1 — Local inference environment**: inventory the PC, install/use Ollama, verify the model, configure CPU-only inference, and make the service reachable from the laptop over LAN with VPN split tunneling.
- [x] **00.2 — API skeleton**: create the ASP.NET Core API, classic Swagger UI, health endpoint, and initial integration tests.
- [x] **00.3 — Engineering conventions**: add `.gitignore` and `.editorconfig`; agree on constructor, field, constant, AAA, and User Secrets conventions.
- [ ] **00.4 — GitHub workflow**: publish/verify the private repository, `main` and `develop`, CI, Issue templates, PR template, labels, milestones, and branch rules.
- [ ] **00.5 — Move to .NET 10 LTS** (`P0`): upgrade the projects, package references, CI SDK, and local development environment together; verify build, tests, and Swagger in the supported IDE.

**Exit criteria:** a clean clone can be restored, built, tested, and run; CI validates Pull Requests; repository workflow and framework target are documented.

## Stage 01 — LLM Fundamentals

**Goal:** understand and implement the application-to-model boundary before introducing agent orchestration.

- [x] **01.1 — Ollama provider integration**: register `IChatClient` using `OllamaSharp`; load endpoint and model from validated `AI:Ollama` configuration; cover provider registration, endpoint/model mapping, lifetime, and invalid configuration with automated tests.
- [x] **01.2 — Chat API contract** (Issue #3): define request/response DTOs and implement the first non-streaming chat endpoint.
  - [x] **01.2.1 — Chat contracts**: add request/response DTOs and request validation.
  - [x] **01.2.2 — Chat application service**: implement `IChatService`/`ChatService` using `IChatClient`; keep provider details outside the application contract.
  - [x] **01.2.3 — Chat controller**: expose `POST /api/chat`, return the response DTO, and propagate request cancellation.
  - [x] **01.2.4 — Chat service unit tests**: verify response mapping, user-message forwarding, and cancellation-token forwarding with `FakeChatClient`.
  - [x] **01.2.5 — API integration tests**: verify valid/invalid HTTP requests and Swagger using `WebApplicationFactory` with a fake `IChatClient`.
  - [x] **01.2.6 — Documentation and acceptance**: documentation, live Ollama smoke test, PR merge into `develop`, and Issue #3 closure confirmed.
- [ ] **01.3 — Conversation messages** (Issue #5): support system, user, and assistant roles; define how conversation history is passed and bounded.
  - [x] **01.3.1 — Conversation contracts**: add ordered message DTOs, role values, and the request contract; reuse the chat response.
  - [x] **01.3.2 — Conversation validation**: validate roles, content, system-message placement, final user role, null entries, and history limits (20 messages, 4,000 UTF-16 code units per message, 8,000 total); 34 new validation test cases passed.
  - [x] **01.3.3 — Application service and message mapping**: map application messages to `ChatMessage`; share the provider call with the single-message endpoint.
  - [x] **01.3.4 — Conversation endpoint**: expose `POST /api/chat/conversation`; live history and system-language instruction verified. Preserve the existing endpoint and semantic message order.
  - [x] **01.3.5 — Service unit tests**: verify response, message role/content/order, a single provider call, cancellation-token forwarding, and rejection of unsupported internal roles.
  - [ ] **01.3.6 — API integration tests**: prepared 21 cases for Swagger, valid histories, invalid HTTP requests, and limits; extract bulky invalid JSON cases to typed `ClassData`. Confirm all integration cases and existing tests pass locally and commit the tests.
  - [ ] **01.3.7 — Documentation and acceptance**: bilingual documentation prepared; positive live multi-turn and system-prompt checks completed. Confirm negative cases and single-message regression, final Release restore/build/test and CI, merge PR into `develop`, then close Issue #5. Persistent memory, token-based history management and tool calling remain out of scope.
- [ ] **01.4 — Generation options** (Issue #7): provider-independent generation controls and validated provider context configuration.
  - [x] **01.4.1 — Contracts**: optional generation options and inclusive limits for both chat endpoints.
  - [x] **01.4.2 — DTO validation**: 27 boundary/null/invalid cases.
  - [x] **01.4.3 — Application mapping**: provider-independent options, mapping to `ChatOptions`, existing overloads preserved.
  - [x] **01.4.4 — Context configuration**: validated `ContextLength`, Ollama adapter, registration and wire-contract tests; 4096/8192 verified against the model.
  - [x] **01.4.5 — Service tests**: mapping, null/zero handling, per-call isolation.
  - [x] **01.4.6 — API integration tests**: 30 HTTP/Swagger scenarios.
  - [x] **01.4.7 — Generation experiments**: [Qwen2.5:3b report](docs/research/01-generation-options/README.md) covers Temperature, TopK, TopP, Seed, MaxOutputTokens, repeatability, cache diagnostics, prompt optimization and formal evaluation.
  - [ ] **01.4.8 — Documentation and acceptance**: bilingual documentation prepared; verify applied files and experiment script/evidence, final Release restore/build/test, CI, merge PR into `develop`, then close Issue #7.
- [ ] **01.5 — Streaming**: expose streamed model output and handle client disconnects/cancellation.
- [ ] **01.6 — Reliability**: handle unavailable model/server, timeouts, cancellation, invalid responses, and bounded retries where appropriate.
- [ ] **01.7 — Baseline benchmark**: record actual model identity, quantization, context, prompt/output token counts, finish reason, load/prefill/decode time, streaming TTFT and tokens/sec. Distinguish cold model, warm model and repeated prompt; compare Qwen2.5:3b and Qwen3.5:9b with explicit thinking settings where supported. See [research methodology](docs/research/01-generation-options/methodology.md).

Optional learning: [LLM internals and mental models](docs/research/01-generation-options/mental-models.md). Next implementation step after 01.4 acceptance is 01.5. The 01.3 acceptance checklist is retained from the previous snapshot; reconcile Issue #5 with GitHub.

**Exit criteria:** Chat API works through `IChatClient`; provider configuration is externalized; request validation, service behavior, HTTP contract, Swagger, and cancellation propagation have deterministic automated coverage; a live Ollama request is verified; provider-failure handling and a repeatable local benchmark are completed in 01.6 and 01.7 respectively.

## Stage 02 — Structured Output and Classification

**Goal:** turn free-form model responses into validated application data.

- [ ] **02.1 — Classification contract**: define support request categories, DTOs, and allowed values.
- [ ] **02.2 — Structured output**: request schema-constrained or otherwise explicitly structured model output.
- [ ] **02.3 — Validation**: validate required fields, enum values, confidence, and malformed/incomplete responses.
- [ ] **02.4 — Support classification endpoint**: migrate the useful `SupportController` PoC scenario into the new API.
- [ ] **02.5 — Evaluation set**: prepare representative prompts and expected classifications; measure correctness and invalid-output rate.

**Exit criteria:** the endpoint returns a typed, validated result; invalid model output is handled explicitly; deterministic tests use a fake `IChatClient`; evaluation examples are versioned without sensitive data.

## Stage 03 — Tools and Function Calling

**Goal:** let a model request narrowly scoped application functions while keeping execution under application control.

- [ ] **03.1 — Tool contracts**: define tool descriptions, input/output DTOs, and clear responsibility boundaries.
- [ ] **03.2 — Read-only tools**: implement safe tools that retrieve demonstrative application data.
- [ ] **03.3 — Invocation lifecycle**: handle tool selection, argument binding, execution, result handoff, and multi-step tool calls.
- [ ] **03.4 — Safety controls**: validate arguments, enforce allowlists and execution limits, and distinguish model proposals from authorized actions.
- [ ] **03.5 — Provider compatibility**: verify tool calling against the selected Ollama version and model tags; document limitations.

**Exit criteria:** tools have typed contracts, deterministic tests, bounded execution, and no unrestricted side effects.

## Stage 04 — Microsoft Agent Framework

**Goal:** introduce a framework-managed agent after understanding the lower-level chat and tool primitives.

- [ ] **04.1 — Compatibility research**: evaluate the current Microsoft Agent Framework version, its .NET target, Ollama integration, and `IChatClient` interoperability.
- [ ] **04.2 — First agent**: implement one focused agent with explicit instructions and a narrow responsibility.
- [ ] **04.3 — Sessions and context**: understand conversation/session lifecycle, state, and context boundaries.
- [ ] **04.4 — Middleware and tools**: add middleware, tool registration, and controlled invocation.
- [ ] **04.5 — Agent evaluation**: test expected behavior, tool use, refusal/error paths, and repeatability.

**Exit criteria:** one agent has a documented responsibility, bounded tools, explicit session behavior, and automated tests/evaluations.

## Stage 05 — Agent Workflows

**Goal:** coordinate multiple steps and agents through explicit, observable control flow.

- [ ] **05.1 — Sequential workflow**: execute a fixed sequence of steps.
- [ ] **05.2 — Conditional workflow**: route execution based on validated results.
- [ ] **05.3 — Parallel workflow**: run independent branches and combine their results.
- [ ] **05.4 — Workflow state**: model state, checkpoints, and resumable execution.
- [ ] **05.5 — Failure handling**: cancellation, timeout, retry, compensation, and partial failure behavior.
- [ ] **05.6 — Workflow observability**: correlate workflow, agent, model, and tool execution.

**Exit criteria:** at least one multi-step workflow has explicit state transitions, deterministic tests, cancellation, and traceable execution.

## Stage 06 — Human-in-the-Loop

**Goal:** keep people in control of consequential decisions and actions.

- [ ] **06.1 — Approval step**: pause a workflow and request human approval before a protected action.
- [ ] **06.2 — Resume execution**: persist the pending state and resume safely after approval or rejection.
- [ ] **06.3 — Human feedback**: capture corrections and distinguish accepted, rejected, and edited model proposals.
- [ ] **06.4 — Audit and safety**: record who approved what; enforce permissions and idempotency for side effects.

**Exit criteria:** a workflow can pause, await a human decision, resume, and produce an auditable record without duplicate side effects.

## Stage 07 — Retrieval-Augmented Generation (RAG)

**Goal:** ground model responses in retrievable source material and provide provenance.

- [ ] **07.1 — Ingestion pipeline**: accept a controlled set of document formats and track source metadata.
- [ ] **07.2 — Extraction and normalization**: extract text and normalize metadata while preserving source references.
- [ ] **07.3 — Chunking**: compare chunking strategies and preserve document/page/section provenance.
- [ ] **07.4 — Embeddings**: integrate `IEmbeddingGenerator` and evaluate the available Qwen embedding model.
- [ ] **07.5 — Vector storage**: add a vector store (initial candidate: PostgreSQL with pgvector).
- [ ] **07.6 — Retrieval**: implement semantic retrieval, then compare hybrid search and reranking.
- [ ] **07.7 — Grounded answers**: return source references and make insufficient evidence explicit.
- [ ] **07.8 — RAG evaluation**: measure retrieval relevance, answer faithfulness, and citation correctness.

**Exit criteria:** documents can be ingested and retrieved with provenance; generated answers expose supporting sources; retrieval and answer quality have a repeatable evaluation set.

## Stage 08 — Knowledge Graph and KAG Research

**Goal:** represent entities and relationships explicitly and evaluate graph-based knowledge retrieval alongside RAG.

- [ ] **08.1 — Concept research**: distinguish Knowledge Graph, GraphRAG, and OpenSPG KAG; record terminology and select a bounded experiment.
- [ ] **08.2 — Knowledge schema**: define entities, relations, attributes, and provenance for the demo domain.
- [ ] **08.3 — Entity extraction**: extract and normalize entities from source documents.
- [ ] **08.4 — Relation extraction**: identify relations and preserve evidence/provenance.
- [ ] **08.5 — Graph persistence and queries**: store the graph and execute explicit graph queries.
- [ ] **08.6 — Multi-hop and hybrid retrieval**: combine graph traversal with vector/text retrieval.
- [ ] **08.7 — Evaluation**: compare graph-based retrieval with the RAG baseline on questions that require relationships or multi-hop reasoning.

**Exit criteria:** a small knowledge graph is queryable, evidence is traceable, and its value is demonstrated against a RAG baseline. The implementation choice is based on the experiment, not the acronym.

## Stage 09 — Engineering Quality and Production Readiness

**Goal:** make behavior measurable, secure, resource-aware, and maintainable.

- [ ] **09.1 — Observability**: add OpenTelemetry traces, metrics, and structured logs across API, model, tools, and workflows.
- [ ] **09.2 — Evaluation harness**: automate model/agent/workflow evaluations and benchmark comparisons.
- [ ] **09.3 — Prompt management**: version prompts and record which prompt/model/config produced a result.
- [ ] **09.4 — Security and guardrails**: address prompt injection, untrusted retrieved content, output validation, and tool authorization.
- [ ] **09.5 — Resource governance**: control concurrency, queueing, timeouts, context sizes, and memory-heavy operations.
- [ ] **09.6 — Persistence and resilience**: define persistence boundaries, recovery behavior, and failure handling.
- [ ] **09.7 — Architecture and quality gates**: add architecture tests, analyzers, dependency checks, and CI quality gates.

**Exit criteria:** core scenarios have observable execution, measurable quality, bounded resource use, explicit security controls, and repeatable CI checks.

## Stage 10 — Portfolio Release

**Goal:** present the lab as a coherent engineering project rather than a collection of experiments.

- [ ] **10.1 — Capstone scenario**: implement an AI Service Desk scenario combining classification, tools, workflows, knowledge retrieval, and human approval.
- [ ] **10.2 — Demo experience**: provide documented API examples and, only if useful, a small demo UI.
- [ ] **10.3 — Architecture book**: document architecture, decisions (ADRs), data flows, and trade-offs.
- [ ] **10.4 — Bilingual documentation**: keep README and key usage documentation in English and Russian.
- [ ] **10.5 — Reproducible demo**: provide safe sample data, setup instructions, and benchmark/evaluation results.
- [ ] **10.6 — Release `v1.0.0`**: publish release notes and a stable portfolio snapshot.

**Exit criteria:** a reviewer can understand the architecture, run the demo, inspect tests/evaluations, and follow the documented design decisions.

## Optional Track — ML Engineering

This track is intentionally separate from AI application engineering. Local hardware is suitable for inference experiments, not substantial model training.

- [ ] **ML.1 — Dataset fundamentals**: data quality, labels, train/validation/test splits, leakage, and licensing.
- [ ] **ML.2 — Baseline evaluation**: define task metrics and establish a non-fine-tuned baseline.
- [ ] **ML.3 — Adaptation research**: compare prompting, RAG, fine-tuning, LoRA, and QLoRA; identify when each is appropriate.
- [ ] **ML.4 — Training experiment**: run a small controlled experiment on suitable GPU infrastructure.
- [ ] **ML.5 — Evaluation and serving**: compare before/after results and test serving the adapted model locally where supported.

## GitHub milestone plan

Create these milestones with the bootstrap script in `scripts/github/Initialize-GitHubMetadata.ps1`:

| Milestone | Roadmap scope | Intended outcome |
|---|---|---|
| `v0.1.0 - LLM Foundations` | Stages 00–02 | Supported project baseline, chat API, structured output |
| `v0.2.0 - Tools and Agents` | Stages 03–04 | Safe tools and first framework-managed agent |
| `v0.3.0 - Workflows and HITL` | Stages 05–06 | Orchestrated workflows with human approval |
| `v0.4.0 - Knowledge Systems` | Stages 07–08 | Evaluated RAG and graph-based retrieval |
| `v0.5.0 - Engineering Quality` | Stage 09 | Observability, evaluation, security, resource governance |
| `v1.0.0 - Portfolio Release` | Stage 10 | Reproducible capstone and portfolio documentation |
| `ML - Optional Track` | Optional ML track | Independent ML experiments |

## Definition of Done

A roadmap task is complete when:

- its acceptance criteria are met;
- implementation follows the repository coding conventions;
- tests cover the behavior and use AAA structure;
- `dotnet restore`, `dotnet build`, and `dotnet test` pass;
- no credentials, private data, or model binaries are committed;
- relevant documentation and this roadmap are updated;
- the Pull Request is merged into `develop` and the Issue is closed/updated.
