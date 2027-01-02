# Research 03 — Reliable LLM Integration

[Русская версия](README.ru.md)

**Roadmap:** 01.6 — Reliability  
**Research stage:** 01.6.9 — Fault Injection Experiments  
**Date:** 2027-01-02  
**GitHub Issue:** #13

## Abstract

This research investigates how an LLM integration behaves
when external dependencies fail, return invalid responses,
exceed operation deadlines or receive cancelled requests.

The objective is not to eliminate failures, but to make
application behavior predictable, observable and recoverable.

A provider-independent reliability pipeline was implemented
using Microsoft.Extensions.AI, OllamaSharp and ASP.NET Core.

The implementation was evaluated through automated tests,
real Ollama experiments and controlled HTTP fault injection.

### Key results

| Metric | Result |
|---|---:|
| Automated tests before Reliability | 183 |
| Automated tests after Reliability Regression | 345 |
| Additional automated tests | 162 |
| Increase in test count | 88.5% |
| Repeated reliability regression executions | 84/84 passed |
| Experimental reports | 14 |
| Experimental API requests | 49/49 passed |
| Real Ollama environment | 29 requests |
| Controlled HTTP environment | 20 requests |
| Main experimental scenarios | 10/10 passed |

Passing negative experiments means that the application
handled the injected failure according to the expected
contract. It does not mean that all requests returned HTTP 200.

## 1. Research Questions

- Can provider failures be classified independently
  of the underlying transport exceptions?
- Can the application enforce an operation deadline?
- Does cancellation propagate to external dependencies?
- Can malformed or incomplete responses be rejected?
- Can transient failures be retried safely?
- Does streaming preserve a consistent error contract
  after the HTTP response has started?
- Can the application recover without being restarted?

The research focuses on engineering reliability,
rather than model accuracy or inference performance.

## 2. Initial Problem

An LLM provider is an external dependency, even when
it runs locally on the same machine.

A successful integration must account for:

- Unavailable providers and models.
- Connection failures and provider overload.
- Slow or stalled responses.
- Client disconnection and cancellation.
- Invalid JSON and incomplete response streams.
- Failures occurring after partial text delivery.
- Duplicate requests caused by automatic retries.
- Unexpected exceptions and diagnostic information leakage.

A basic HTTP client does not provide a complete solution
to these problems.

Reliability must be designed as part of the application
contract.

## 3. Architecture

The integration is implemented using composable
IChatClient decorators.

```text
HTTP API
    |
ChatService
    |
TimeoutChatClient
    |
RetryChatClient
    |
Ollama generation options
    |
OllamaExceptionMappingChatClient
    |
OllamaResponseValidationChatClient
    |
OllamaApiClient
    |
HttpClient
    |
OllamaErrorResponseHandler
    |
SocketsHttpHandler
    |
Ollama / Controlled HTTP Fake
```

The pipeline is presented in invocation order.

### Responsibility separation

| Component | Responsibility |
|---|---|
| TimeoutChatClient | Operation deadline and cancellation classification |
| RetryChatClient | Bounded retry execution |
| OllamaRetryPolicy | Provider-specific retry eligibility |
| OllamaExceptionMappingChatClient | Translation of provider exceptions |
| OllamaResponseValidationChatClient | Response and stream completion validation |
| OllamaChatResponseJsonConverter | Wire-level response validation |
| OllamaErrorResponseHandler | HTTP error handling and response disposal |
| ChatService | Application-level text response validation |
| IExceptionHandler | Public HTTP error contract |
| ChatController | HTTP and SSE protocol semantics |

Provider-specific implementation details remain within
the infrastructure layer.

The application layer works with its own failure contracts
rather than depending directly on Ollama exceptions.

### Pipeline ordering

Timeout is outside Retry.

Consequently, all retry attempts and retry delays consume
the same operation time budget.

Exception mapping is inside Retry, allowing retry decisions
to be based on classified application failures.

Response validation is performed before the result is
accepted by the application.

Streaming operations are not automatically retried.

## 4. Reliability Configuration

Default application configuration:

| Setting | Default | Allowed range |
|---|---:|---:|
| RequestTimeoutSeconds | 180 | 1–900 |
| ConnectTimeoutSeconds | 5 | 1–60 |
| MaxRetries | 1 | 0–2 |
| RetryDelayMilliseconds | 250 | 1–5000 |

Connection timeout must not exceed the request timeout.

Configuration is validated during application startup.

HttpClient.Timeout is disabled to avoid an additional
independent HTTP timeout competing with the operation
deadline.

Connection timeout is configured separately through
SocketsHttpHandler.

The request timeout is a cooperative operation deadline.
It is not a guarantee of an exact HTTP response duration.

## 5. Failure Classification

Known provider failures are translated into typed
application exceptions.

| Application exception | Error code | HTTP status |
|---|---|---:|
| ProviderUnavailableException | provider_unavailable | 503 |
| ModelUnavailableException | model_unavailable | 503 |
| ProviderOverloadedException | provider_overloaded | 503 |
| ProviderTimeoutException | provider_timeout | 504 |
| InvalidProviderResponseException | invalid_provider_response | 502 |
| ProviderException | provider_error | 502 |
| Unexpected exception | internal_error | 500 |

These HTTP statuses are application-level decisions.
They are not necessarily identical to upstream statuses.

For example, an HTTP 404 received from the configured
Ollama chat endpoint is classified as model_unavailable
and exposed through the application as HTTP 503.

HTTP 429 and 503 from the provider are classified
as provider overload, but their retry eligibility differs.

Caller cancellation is handled separately.
It is not classified as provider timeout.

An already disconnected client is not guaranteed to
receive an HTTP error response.

## 6. Timeout and Cancellation

Two cancellation sources are distinguished:

- Caller cancellation.
- Operation timeout.

A linked CancellationTokenSource propagates cancellation
through the integration pipeline.

Caller cancellation has priority when both sources
are observed as cancelled.

The same cancellation token reaches the provider
HTTP operation and the asynchronous stream reader.

### Cancellation during provider stream reads

During implementation, a cancellation issue was
identified in OllamaSharp 5.5.0.

A stalled response body did not reliably terminate
when cancellation was requested.

Four regression cases were introduced:

- Timeout before the first provider delta.
- Timeout after the first provider delta.
- Caller cancellation before the first provider delta.
- Caller cancellation after the first provider delta.

The cases reproduced the issue on version 5.5.0
and passed after upgrading to version 5.5.3.

This provided RED/GREEN regression evidence for
the dependency upgrade.

Additional tests covered cancellation during
HTTP error response body reads.

A dedicated HTTP delegating handler was introduced
to ensure cancellable error-body processing and
response disposal on failure.

The implementation demonstrates why cancellation
must be tested throughout the dependency chain,
rather than assumed from the presence of a token parameter.

## 7. Response Validation

A successful HTTP response is not sufficient evidence
of a successful provider operation.

The implementation validates:

- JSON response structure.
- Provider error objects.
- Required completion flags.
- Chat message structure.
- Presence of the final done=true marker.
- Absence of provider updates after completion.
- Nonempty application-level text responses.

Whitespace chunks are preserved where necessary
to reconstruct streaming text.

A stream ending without a valid completion marker
is treated as an invalid provider response.

The current validation contract is intended for
text-generation endpoints.

Tool calls and other structured model outputs require
their own application-level validation rules.

## 8. Bounded Retry

Automatic retry is intentionally conservative.

The current policy permits buffered retry for:

1. HTTP 503 returned by the direct Ollama provider.
2. A confirmed connection-refused transport failure.

The policy does not automatically retry:

- Caller cancellation.
- Provider timeout.
- Missing models.
- HTTP 429.
- Invalid provider responses.
- Unknown transport failures.
- Unexpected application exceptions.
- Streaming operations.

HTTP 429 retry is deferred until an explicit
Retry-After policy is introduced.

Maximum attempts:

```text
MaximumAttempts = 1 + MaxRetries
```

Messages are materialized once, and generation options
are cloned for each buffered attempt.

Retry delays are cancellable and consume the same
operation deadline.

This policy is designed for the current direct local
Ollama integration.

It must not be copied to arbitrary external APIs
without evaluating operation semantics and idempotency.

Identical request bodies do not guarantee that an
operation is safe to repeat.

## 9. HTTP and SSE Error Contracts

Before HTTP response headers have been sent,
known failures are returned as ProblemDetails.

Example:

```json
{
  "title": "LLM generation timed out.",
  "status": 504,
  "code": "provider_timeout",
  "traceId": "..."
}
```

After a streaming response has started,
its HTTP status can no longer be changed.

The application returns a terminal SSE error event:

```text
event: delta
data: {"text":"Partial response"}

event: error
data: {"code":"provider_timeout","message":"LLM generation timed out.","traceId":"..."}
```

A successful stream ends with:

```text
event: completed
data: {}
```

### Streaming terminal semantics

| Condition | HTTP | Terminal result |
|---|---:|---|
| Successful generation | 200 | completed |
| Failure before response starts | 4xx/5xx | ProblemDetails |
| Failure after response starts | 200 | error |
| Client disconnect | Previously sent status, if any | Transport interruption |

A disconnected client may not receive a terminal event.

The consumer must distinguish successful stream completion
from unexpected EOF and local cancellation.

The public error contract does not expose
internal exception messages or stack traces
for the tested failure scenarios.

## 10. Experimental Environment

| Setting | Value |
|---|---|
| Operating system | Windows |
| CPU | AMD Ryzen 5 5600 |
| RAM | 32 GB |
| Inference device | CPU |
| Application target framework | .NET 9 |
| Microsoft.Extensions.AI | 10.8.0 |
| OllamaSharp | 5.5.3 |
| Ollama runtime | 0.40.3 |
| Model | qwen2.5:3b |
| Model ID | 357c53fb659c |
| Runtime context length | 4096 |
| Loaded model memory | Approximately 2.2 GB |
| Experiment client | PowerShell 7.6.11 |
| API environment | Production |
| API endpoint | http://127.0.0.1:5006 |
| Real provider endpoint | http://127.0.0.1:11434 |
| Controlled provider endpoint | http://127.0.0.1:11435 |

The model, CPU execution mode and context length
were inspected using ollama ps during real-model runs.

The application revision recorded in all 14 reports:

```text
ca2e53165a8c9a5901d7ab3d5abfac632cc7f71f
```

The experiment harness evolved during the research.
Its SHA256 values are preserved in the applicable reports.

Later reports explicitly record the uncommitted state
of the experimental files.

The recorded Git revision is the application baseline,
not a claim that every experiment used an identical,
clean repository state.

## 11. Methodology

Three verification levels were used.

### Level 1 — Automated component tests

Test doubles and scripted HTTP message handlers
allow deterministic verification of:

- Failure classification.
- Cancellation and timeout.
- Response validation.
- Retry eligibility and attempt limits.
- Error contracts.

### Level 2 — Full application regression

WebApplicationFactory exercises the application
using its real dependency injection configuration,
while replacing the provider transport.

Twenty-eight additional regression cases were introduced.

The complete automated suite reached 345 passing tests.

The reliability regression class was executed three
additional times:

| Run | Passed | Duration |
|---|---:|---:|
| 1 | 28/28 | 12.121 s |
| 2 | 28/28 | 11.965 s |
| 3 | 28/28 | 11.920 s |

These are locally reported test results.

### Level 3 — External HTTP fault injection

The actual ASP.NET Core application communicates
with either real Ollama or a separate HTTP fault server.

The fault server supports:

- Stalled response bodies.
- Malformed JSON before and after the first delta.
- Transient HTTP 503.
- Persistent HTTP 503.
- Actual provider request counting.
- Request-body equality checks across retries.

Management endpoints reset each experiment and
return its observed attempt count.

Experiments were executed sequentially without
unrelated requests to the fault server.

### Measurement principles

- Preserve raw experimental reports.
- Define expected outcomes before execution.
- Compare expected and actual protocol contracts.
- Distinguish client observations from provider observations.
- Verify retry counts directly where possible.
- Verify recovery after real provider failures.
- Treat elapsed time as descriptive evidence,
  not proof of internal execution stages.

## 12. Experiment Matrix

| ID | Scenario | Environment | API requests | Result |
|---|---|---|---:|---|
| BASE | Baseline, including pre-cancellation warmup | Real Ollama | 8 | PASS |
| EXP-01 | Provider unavailable | Real Ollama | 4 | PASS |
| EXP-02 | Model unavailable | Real Ollama | 4 | PASS |
| EXP-03 | Timeout before first delta | Real Ollama | 4 | PASS |
| EXP-04 | Timeout after first delta | Controlled HTTP | 2 | PASS |
| EXP-05a | Client cancellation | Controlled HTTP | 4 | PASS |
| EXP-05b | Client cancellation | Real Ollama | 1 | PASS |
| EXP-06a | Invalid response before delta | Controlled HTTP | 4 | PASS |
| EXP-06b | Invalid response after delta | Controlled HTTP | 2 | PASS |
| EXP-07 | Retry recovery | Controlled HTTP | 4 | PASS |
| EXP-08 | Retry exhaustion | Controlled HTTP | 4 | PASS |
| EXP-09 | Recovery after outage and cancellation | Real Ollama | 8 | PASS |
| | Total | | 49 | 49/49 |

The matrix contains ten main scenarios, with additional
subcases and repeated baseline/recovery measurements.

## 13. Experimental Results

### 13.1. Baseline, provider failure and recovery

All four chat endpoints successfully returned text
before fault injection.

Stopping Ollama while keeping the API running
produced HTTP 503 with provider_unavailable.

Restarting Ollama restored all four endpoints
without restarting the API.

The API process retained PID 7756 during this sequence.

| Endpoint | Baseline (ms) | Unavailable (ms) | Recovery (ms) |
|---|---:|---:|---:|
| Chat | 5076.11 | 4393.56 | 2933.24 |
| Conversation | 679.24 | 4343.30 | 621.56 |
| Chat Stream | 711.02 | 2040.74 | 682.16 |
| Conversation Stream | 658.53 | 2034.83 | 629.90 |

Provider-unavailable latency was approximately
4.37 seconds for buffered requests and
2.04 seconds for streaming requests.

This is consistent with the retry policy,
but the exact attempt count was not recorded
during this real-provider experiment.

The slower first successful request is consistent
with model loading and initialization.

Their individual costs were not isolated.

### 13.2. Model unavailable

With Ollama running, the application was configured
to use a nonexistent model.

All four endpoints returned HTTP 503
with model_unavailable.

Measured durations:

| Endpoint | Total (ms) |
|---|---:|
| Chat | 230.63 |
| Conversation | 27.58 |
| Chat Stream | 27.88 |
| Conversation Stream | 17.02 |

The experiment demonstrates that transport availability
and model availability are separate conditions.

### 13.3. Timeout before response

The operation timeout was reduced to one second.

The model was unloaded before each request
to increase the probability of exceeding the deadline
before text delivery.

All four endpoints returned HTTP 504
with provider_timeout.

| Endpoint | Total (ms) |
|---|---:|
| Chat | 1214.52 |
| Conversation | 1030.42 |
| Chat Stream | 1032.07 |
| Conversation Stream | 1020.79 |

Mean duration: 1074.45 ms.

The last three requests averaged 1027.76 ms.

The difference from the configured deadline includes
application processing, cancellation propagation
and response handling. Individual contributions
were not measured.

Cold-model execution helped reproduce this condition,
but does not guarantee a timeout before the first
delta on every machine or runtime state.

### 13.4. Timeout after the first delta

The controlled HTTP server returned one valid text
fragment and then stalled for ten seconds.

The application deadline was three seconds.

| Endpoint | Headers (ms) | Total (ms) | SSE sequence |
|---|---:|---:|---|
| Chat Stream | 271.83 | 3136.72 | delta → error |
| Conversation Stream | 12.88 | 3017.40 | delta → error |

Both responses retained HTTP 200 and ended with
provider_timeout rather than completed.

The fault server console confirmed cancellation
of both upstream HTTP requests.

The experiment verifies cancellation propagation
over a real HTTP connection to the controlled server.

### 13.5. Client cancellation

The controlled cancellation experiment used a
180-second application deadline.

Buffered requests were cancelled after one second.
Streaming requests were cancelled 250 milliseconds
after the first complete delta.

| Endpoint | First delta (ms) | Total (ms) |
|---|---:|---:|
| Chat | — | 1027.32 |
| Conversation | — | 1004.20 |
| Chat Stream | 46.22 | 312.65 |
| Conversation Stream | 5.97 | 261.72 |

All four caller cancellations were observed.

The independent safety guard did not trigger.

The controlled provider reported cancellation
of all four HTTP requests.

The deepest recorded exception was SocketException.
The measurement script classified cancellation
using the full exception chain.

### Real Ollama cancellation

A separate experiment used curl with a
three-second client deadline.

| Metric | Observed value |
|---|---:|
| HTTP status | 200 |
| curl exit code | 28 |
| Complete SSE delta events | 49 |
| Bytes received, reported by curl | 1636 |
| Terminal SSE event | Absent |
| Total measured time | 3077.44 ms |
| Recovery requests | 4/4 passed |

The client stopped receiving text during generation.

All four subsequent API requests succeeded
without restarting the API or Ollama.

Mean recovery duration: 655.12 ms.

This demonstrates client-side cancellation
and subsequent service availability.

The exact time at which real model computation stopped
was not measured.

### 13.6. Invalid provider response

Malformed JSON was injected before and after
the first valid delta.

| Scenario | HTTP | Result | Provider attempts |
|---|---:|---|---:|
| Before delta | 502 | invalid_provider_response | 1 |
| After delta | 200 | delta → error | 1 |

All six requests passed.

No automatic retries were observed.

The injected private diagnostic marker was not
exposed in any public response.

### 13.7. Retry recovery and exhaustion

The application was configured with:

- MaxRetries = 2.
- RetryDelayMilliseconds = 250.
- RequestTimeoutSeconds = 180.

The controlled server returned HTTP 503 on the
first attempt in the recovery experiment.

For exhaustion, every attempt returned HTTP 503.

| Endpoint | Recovery attempts | Exhaustion attempts |
|---|---:|---:|
| Chat | 2 | 3 |
| Conversation | 2 | 3 |
| Chat Stream | 1 | 1 |
| Conversation Stream | 1 | 1 |

Buffered recovery returned HTTP 200
with the expected text.

Streaming recovery returned HTTP 503
without performing an automatic retry.

Retry exhaustion returned HTTP 503
with provider_overloaded.

All repeated buffered requests had identical
request bodies according to the fault server.

| Scenario | Buffered mean (ms) | Streaming mean (ms) |
|---|---:|---:|
| Retry recovery | 272.87 | 6.49 |
| Retry exhaustion | 528.38 | 3.47 |

The durations are consistent with one 250 ms delay
and two 250 ms delays respectively.

Exact inter-attempt timing was not measured.

Unlike the earlier real-provider outage experiment,
the attempt counts were directly verified.

Across the final four controlled reports,
14 API requests produced 20 provider requests.

## 14. Automated Test Evolution

| Roadmap stage | Total tests |
|---|---:|
| Initial state | 183 |
| 01.6.2 — Reliability Options | 197 |
| 01.6.3 — Provider Failure Mapping | 210 |
| 01.6.4 — Timeout & Cancellation | 227 |
| 01.6.5 — Response Validation | 246 |
| 01.6.6 — Bounded Retry | 264 |
| 01.6.7 — HTTP & SSE Error Handling | 317 |
| 01.6.8 — Reliability Regression | 345 |

The number of automated tests increased by 162.

This is an increase in test count, not a measured
code coverage percentage.

The reported regression results precede the final
documentation acceptance.

## 15. Engineering Conclusions

### Failure classification

Different failures require different handling strategies.

A connection failure, missing model, malformed response
and caller cancellation must not be treated as
equivalent errors.

### Deadline ownership

A deadline defines the time budget of an operation.

Retry must operate within that budget.

### Cancellation ownership

Timeout and caller cancellation may use the same
technical mechanism but have different semantics.

### Cancellation propagation

Cancellation must reach the operation consuming
the external resource.

### Response validation

Transport success does not establish semantic success.

### Bounded retry

Retry is a controlled recovery strategy,
not a universal exception handler.

### Recoverability

An external dependency failure must not permanently
damage the application's ability to process new requests.

### Logging

Expected exceptions should be classified before
deciding their logging severity.

The goal is to preserve actionable diagnostic information,
not to record every exception as an unexpected failure.

The current implementation establishes failure classification
and public error contracts.

A complete structured logging and telemetry policy
remains future work.

### Fault injection

Failure scenarios should be reproduced deliberately,
with explicit expected outcomes and observable evidence.

The same principles apply to databases, message brokers,
background jobs and external enterprise APIs.

See the general-purpose
[Reliability Engineering Cheatsheet](../../cheatsheets/reliability-cheatsheet.md).

## 16. Limitations and Technical Debt

This research evaluates one local application,
one provider runtime and a limited set of failure modes.

The following limitations remain:

- Experiments were sequential.
- Production load and throughput were not evaluated.
- No reverse proxy or distributed deployment was tested.
- Real inference cancellation timing was not measured.
- Exact retry-delay timing was not measured.
- Early real-provider retry counts were not instrumented.
- Latency measurements use a small descriptive sample.
- The harness evolved during the research.
- Report configuration values are partially declarative.
- The incomplete-response compatibility filter depends
  on a specific OllamaSharp exception message.
- HTTP error response body size is not explicitly bounded.
- The HTTP 503 retry policy assumes a direct Ollama provider.
- Public error sanitization does not establish complete
  server-log sanitization.
- Circuit Breaker, Bulkhead, Retry-After, adaptive backoff
  and resource governance are not implemented here.

The experiments demonstrate the behavior of the
tested implementation under the specified conditions.

They do not establish production-grade availability,
a universal retry policy or protection against every
distributed system failure.

## 17. Evidence

The raw reports are preserved in the evidence directory.

| Evidence | File |
|---|---|
| Initial baseline | [JSON](evidence/reliability-baseline-20270102-143035.json) |
| Provider unavailable | [JSON](evidence/reliability-provider-unavailable-20270102-143455.json) |
| Recovery after outage | [JSON](evidence/reliability-recovery-20270102-144357.json) |
| Model unavailable | [JSON](evidence/reliability-model-unavailable-20270102-144646.json) |
| Timeout before delta | [JSON](evidence/reliability-timeout-before-first-delta-20270102-145151.json) |
| Timeout after delta | [JSON](evidence/reliability-timeout-after-first-delta-20270102-151211.json) |
| Controlled cancellation | [JSON](evidence/reliability-cancellation-20270102-151809.json) |
| Pre-cancellation baseline | [JSON](evidence/reliability-baseline-20270102-152121.json) |
| Real Ollama cancellation | [JSON](evidence/reliability-cancellation-real-20270102-152337.json) |
| Recovery after cancellation | [JSON](evidence/reliability-recovery-20270102-152414.json) |
| Invalid response before delta | [JSON](evidence/reliability-invalid-response-before-delta-20270102-153136.json) |
| Invalid response after delta | [JSON](evidence/reliability-invalid-response-after-delta-20270102-153217.json) |
| Retry recovery | [JSON](evidence/reliability-retry-recovery-20270102-153241.json) |
| Retry exhaustion | [JSON](evidence/reliability-retry-exhaustion-20270102-153303.json) |

[Evidence manifest](evidence/manifest.json)

The manifest contains the report count,
measurement count, passing and failing measurements,
application revisions and file SHA256 hashes.

The reported evidence summary is:

```text
Reports:      14
Measurements: 49
Passed:       49
Failed:        0
```

The real cancellation report contains a single
measurement at its JSON root.

Other reports contain a results array.

The manifest accounts for both formats without
modifying the original evidence.

Console observations and reported automated test
results supplement the JSON evidence.

They are distinct from the raw HTTP measurements.

## 18. Reproduction

Experiment tools:

- [Reliability harness](../../../tests/experiments/Measure-ChatReliability.ps1)
- [Cancellation harness](../../../tests/experiments/Measure-ChatCancellation.ps1)
- [Controlled HTTP fault server](../../../tests/experiments/OllamaFaultServer/Program.cs)

The final harness includes additional validation
and instrumentation introduced during the research.

New measurements should be stored separately
from the original evidence.

The original reports must not be overwritten.

## 19. Final Assessment

The research demonstrates a transition from a basic
LLM integration to a composable reliability pipeline
with explicit failure and recovery contracts.

All planned fault injection scenarios completed
with their expected outcomes.

No production implementation changes were required
during the fault injection series itself.

Reliability is not the absence of exceptions.

It is predictable behavior under failure,
supported by reproducible engineering evidence.