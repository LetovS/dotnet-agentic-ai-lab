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

Status checkpoint: **2027-01-02, 01.7 research and offline analysis complete** on the Issue #15 branch. Final local/CI acceptance, merge and Issue closure remain to be confirmed. Last previously confirmed merge: PR #14, Issue #13 closed, `8180f3feaee7732456f4be487ce354bf3d111a5a`.

| Area | Current state |
|---|---|
| API | ASP.NET Core Web API on `net9.0`; four chat endpoints for buffered/streaming single-message and stateless conversation requests |
| API documentation | Classic Swagger UI in Development; request, response and error schemas |
| AI abstraction | `IChatClient` via OllamaSharp 5.5.3; Microsoft.Extensions.AI 10.8.0; validated `AI:Ollama` configuration |
| Reliability | Shared deadline; caller cancellation; bounded buffered retry; typed failure mapping; wire and text validation; ProblemDetails/SSE errors |
| Tests | xUnit v3 / Microsoft Testing Platform; 345 passing tests at 01.6 acceptance; scripted transport and full DI regression; no live provider dependency |
| Local inference | API and Ollama on the same Windows PC in the latest study; `qwen2.5:3b`, CPU mode, context 4096; separate LAN host also supported |
| Research | Generation options, streaming and reliability reports EN/RU; reliability 14 reports / 49 passing checks; baseline benchmark 230 primary requests / 125 measurements / 40 comparable application pairs; [report](docs/research/04-baseline-benchmark/README.md) |
| Coding style | `.editorconfig`: no primary constructors, private `_camelCase` fields, uppercase constants, AAA tests |
| Secrets | Local credentials belong in ASP.NET Core User Secrets; never commit secrets |
| Branches | `main` for stable milestones, `develop` for integration |
| Delivery | CI only; DEV-01 PowerShell workflow exercised through actual PR merge and Issue closure; remote protection settings not re-audited |

> **Framework support warning:** `.NET 9` reached end of support on November 10, 2026. It is retained temporarily for the current tooling baseline. Migration to `.NET 10 LTS` and a compatible IDE remains an open P0 item (`00.5`). See the [official .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy) and [Visual Studio/.NET compatibility table](https://learn.microsoft.com/en-us/dotnet/articles/core/windows-prerequisites).


---

## Stage 00 — Project Foundation

**Goal:** establish a reproducible development environment and a disciplined repository workflow.

- [x] **00.1 — Local inference environment**: inventory the PC, install/use Ollama, verify the model, configure CPU-only inference, and make the service reachable from the laptop over LAN with VPN split tunneling.
- [x] **00.2 — API skeleton**: create the ASP.NET Core API, classic Swagger UI, health endpoint, and initial integration tests.
- [x] **00.3 — Engineering conventions**: add `.gitignore` and `.editorconfig`; agree on constructor, field, constant, AAA, and User Secrets conventions.
- [ ] **00.4 — GitHub workflow**: repository, `main`/`develop`, CI, Issue and PR templates, metadata scripts and [DEV-01 workflow automation](scripts/github/README.md) are in place; the actual Issue #13 / PR #14 lifecycle completed successfully. Keep the overall checklist open until remote branch protection and all metadata settings are explicitly verified.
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
- [x] **01.3 — Conversation messages** (Issue #5): support system, user, and assistant roles; define how conversation history is passed and bounded.
  - [x] **01.3.1 — Conversation contracts**: add ordered message DTOs, role values, and the request contract; reuse the chat response.
  - [x] **01.3.2 — Conversation validation**: validate roles, content, system-message placement, final user role, null entries, and history limits (20 messages, 4,000 UTF-16 code units per message, 8,000 total); 34 new validation test cases passed.
  - [x] **01.3.3 — Application service and message mapping**: map application messages to `ChatMessage`; share the provider call with the single-message endpoint.
  - [x] **01.3.4 — Conversation endpoint**: expose `POST /api/chat/conversation`; live history and system-language instruction verified. Preserve the existing endpoint and semantic message order.
  - [x] **01.3.5 — Service unit tests**: verify response, message role/content/order, a single provider call, cancellation-token forwarding, and rejection of unsupported internal roles.
  - [x] **01.3.6 — API integration tests**: Swagger, valid/invalid histories and limits; bulky invalid JSON cases in typed `ClassData`. Integrated in the accepted regression suite.
  - [x] **01.3.7 — Documentation and acceptance**: live multi-turn/system-prompt checks, invalid request and single-message regression, merge into `develop` and Issue #5 closure confirmed. Persistent memory, token-based history management and tool calling remain out of scope.
- [x] **01.4 — Generation options** (Issue #7): provider-independent generation controls and validated provider context configuration.
  - [x] **01.4.1 — Contracts**: optional generation options and inclusive limits for both chat endpoints.
  - [x] **01.4.2 — DTO validation**: 27 boundary/null/invalid cases.
  - [x] **01.4.3 — Application mapping**: provider-independent options, mapping to `ChatOptions`, existing overloads preserved.
  - [x] **01.4.4 — Context configuration**: validated `ContextLength`, Ollama adapter, registration and wire-contract tests; 4096/8192 verified against the model.
  - [x] **01.4.5 — Service tests**: mapping, null/zero handling, per-call isolation.
  - [x] **01.4.6 — API integration tests**: 30 HTTP/Swagger scenarios.
  - [x] **01.4.7 — Generation experiments**: [Qwen2.5:3b report](docs/research/01-generation-options/README.md) covers Temperature, TopK, TopP, Seed, MaxOutputTokens, repeatability, cache diagnostics, prompt optimization and formal evaluation.
  - [x] **01.4.8 — Documentation and acceptance**: bilingual research, methodology and evidence; final verification, merge into `develop` and Issue #7 closure confirmed.
- [x] **01.5 — Streaming** (Issue #9): single-message and conversation SSE endpoints, shared contracts/options, incremental text mapping, cancellation and HTTP integration tests; final PR merged and Issue closed.
  - [x] **01.5.7 — Streaming experiments**: [research EN/RU](docs/research/02-streaming/README.md), 36 requests including 18 warmups, 9 measured pairs with exact text equality. Client TTFC and total time measured separately; no provider token timing claimed.
- [x] **01.6 — Reliability** ([Issue #13](https://github.com/LetovS/dotnet-agentic-ai-lab/issues/13), [PR #14](https://github.com/LetovS/dotnet-agentic-ai-lab/pull/14)): typed failure contracts and a composable reliability pipeline; accepted and merged into `develop`.
  - [x] **01.6.1 — Failure Contract & Design**: application failure types, retry/cancellation semantics, HTTP/SSE behavior.
  - [x] **01.6.2 — Reliability Options**: startup validation of operation/connect timeouts, retry limits and delay.
  - [x] **01.6.3 — Provider Failure Mapping**: infrastructure translation of known provider/transport errors; unexpected exceptions remain distinct.
  - [x] **01.6.4 — Timeout & Cancellation**: shared operation deadline; linked cancellation; cancellable error-body reads; OllamaSharp 5.5.0 → 5.5.3 RED/GREEN regression.
  - [x] **01.6.5 — Response Validation**: JSON contract, completion markers, nonempty application text and stream validation.
  - [x] **01.6.6 — Bounded Retry**: only confirmed connection-refused or direct-provider HTTP 503 for buffered calls; no automatic streaming retry.
  - [x] **01.6.7 — HTTP & SSE Error Handling**: typed ProblemDetails before headers; terminal SSE error after response start; cancellation handled separately.
  - [x] **01.6.8 — Reliability Regression**: 345 total tests passed; 28-case full application/transport suite repeated three times (84/84).
  - [x] **01.6.9 — Fault Injection Experiments**: 49/49 contract checks across 14 reports; real Ollama and separate controlled HTTP server; observed recovery, cancellation and retry counts.
  - [x] **01.6.10 — Documentation & Acceptance**: [research](docs/research/03-reliability/README.md), [reproduction guide](docs/research/03-reliability/reproduction.md), [evidence](docs/research/03-reliability/evidence/manifest.json), [cheatsheet](docs/cheatsheets/reliability-cheatsheet.md) EN/RU; final local tests passed, PR #14 merged and Issue #13 closed.
- [x] **01.7 — Baseline Benchmark** ([Issue #15](https://github.com/LetovS/dotnet-agentic-ai-lab/issues/15)): research deliverables verified offline; final integration/PR gate to be confirmed.
  - [x] **01.7.1 — Benchmark Design & Environment**: [design](docs/research/04-baseline-benchmark/design.md), pinned profiles and task expectations.
  - [x] **01.7.2 — Native Ollama Metrics**: five exploratory probes; explicit CPU-only guard.
  - [x] **01.7.3 — Native Benchmark Harness**: smoke/pilot accepted, version-drift guard and compatibility smoke.
  - [x] **01.7.4 — Cold / Warm / Repeated Prompt**: 30 matched task measurements.
  - [x] **01.7.5 — Model & Thinking Comparison**: 15 additional measurements, budgets 256/1024; no-final-text tracked separately.
  - [x] **01.7.6 — Application Benchmark Harness**: exact upstream replay, deferred capture; 46 Smoke/Pilot requests, 10 comparable pairs.
  - [x] **01.7.7 — Comparative Experiments**: 170 requests, 80 measurements, 40/40 comparable pairs.
  - [x] **01.7.8 — Results & Analysis**: separate inference/client metrics and text-level quality review; 125 primary measurements.
  - [x] **01.7.9 — Documentation & Acceptance**: [bilingual report](docs/research/04-baseline-benchmark/README.md), [reproduction](docs/research/04-baseline-benchmark/reproduction.md), archived evidence and offline analysis verified; local build/tests, CI and merge must still pass before closing Issue #15.

Optional learning: [LLM internals and mental models](docs/research/01-generation-options/mental-models.md). Next: confirm 01.7 repository acceptance, address the independently tracked P0 .NET 10 LTS migration, then Stage 02. Do not mix framework changes into the historical baseline.

**Exit criteria:** Chat API works through `IChatClient`; provider configuration is externalized; request validation, service behavior, HTTP contract, Swagger, and cancellation propagation have deterministic automated coverage; a live Ollama request is verified; provider-failure handling and a repeatable local benchmark are completed in 01.6 and 01.7 respectively.

## Retrospective after 01.7

The seven LLM Fundamentals stages establish the application-to-model boundary before adding agents. The lab now treats model generation as an external operation with a typed contract, cancellation, validation and explicit failure semantics. It does not yet implement autonomous agents, tool execution, persistent sessions, RAG, KAG or a production-ready service desk.

| Completed stage | Engineering result / reusable lesson |
|---|---|
| 01.1 | Provider abstraction and configuration validation; separate transport and model availability from application behavior. |
| 01.2 | Explicit HTTP/Application contracts; deterministic tests independent of inference quality. |
| 01.3 | Preserve semantic message order and stateless context; never confuse caller-provided roles with authorization. |
| 01.4 | Sampling controls and context configuration are different concerns; prompt/cache state can affect output even at fixed seed. Separate HTTP success from response quality. |
| 01.5 | Incremental delivery improves perceived responsiveness in the measured setup; TTFC is not model TTFT and an SSE chunk is not a token. |
| 01.6 | Deadline owns retry budget; cancellation must reach resources; transport success is not semantic success; fault injection verifies failure contracts and recovery. |
| 01.7 | Residency, prefix cache, token budgets and model selection dominate this sequential CPU study; exact replay and paired residuals distinguish inference from delivery; evaluation remains independent. |
| DEV-01 | Issue-to-merge workflow is repeatable with PowerShell, explicit staging and local/CI gates. |

Reliability grew the test count from 183 to 345 (+162, +88.5%). The 49/49 fault injection checks include expected errors; 29 ran in the real-provider environment and 20 against the controlled HTTP server. The final four controlled reports observed 20 upstream requests for 14 API requests. This is evidence for behavior under the tested conditions, not production throughput or availability. See the [research](docs/research/03-reliability/README.md) for RED/GREEN dependency regression and experiment limitations.

### Open technical debt and boundaries

These are follow-up candidates linked to existing roadmap areas, not newly accepted work or automatically created Issues.

| Priority / area | Remaining work |
|---|---|
| P0 / 00.5 | Migrate all projects to .NET 10 LTS; verify dependencies, IDE, CI, Swagger and tests. Do not publish or deploy the unsupported baseline as production-ready. |
| 00.4 | Explicitly verify remote branch protection, required checks and metadata; local scripts and a successful PR are not proof of every remote rule. |
| 09.2 | Extend the completed 01.7 sequential baseline to concurrency, resource telemetry, more models/tasks and controlled load. |
| 09.1 / 09.4 | Structured logging, trace/metric correlation and safe diagnostic payloads. Expected provider failures still generate error logs in the .NET 9 exception middleware; public error sanitization is not server-log sanitization. |
| 09.4 / 09.5 | Bound HTTP error body size and resource consumption; audit trust boundaries, concurrency, admission control and backpressure. |
| 09.6 | Evaluate Circuit Breaker, Bulkhead, Retry-After, backoff/jitter and operation idempotency before generalizing the current direct-Ollama retry policy. |
| 09.7 | Replace or regression-test the OllamaSharp incomplete-response exception-message compatibility filter during dependency upgrades; review cancellation cleanup analyzer warnings and architecture checks. |
| 02 / 03 | Extend response validation deliberately for structured output and tool calls; the present nonempty-text contract must not be blindly applied to tool-only responses. |

### Evidence integrity and reproducibility

Historical raw reports must not be reserialized or overwritten. The reliability manifest hashes refer to the original report bytes. A repository audit found that `*.json text eol=lf` normalized all 14 original CRLF reports. Each original is restored byte-for-byte; the evidence-local `.gitattributes` disables text conversion for `reliability-*.json` only. The original manifest is unchanged. The archive audit also found PowerShell harnesses checked out with CRLF: after LF normalization, the current streaming, final reliability and cancellation script hashes match their recorded historical hashes. Keep reporting the actual hash of an executed script; do not mistake line-ending equivalence for identical executed bytes or infer that earlier harness revisions are preserved.

### Benchmark follow-up

Primary baseline: [01.7 report](docs/research/04-baseline-benchmark/README.md). Offline analysis verifies 2904 archived files and 970 primary entity hashes. All 40 application pairs are comparable; average residual deltas +1.293 ms buffered / +0.477 ms streaming. These are local sequential timings, not CPU-time or SLA claims. Seven thinking responses had no final text; the small model repeatedly returned a wrong context answer. Next learning goals: structured output, deterministic tool execution and task-specific evaluation; model routing and concurrency remain separate future work.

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
