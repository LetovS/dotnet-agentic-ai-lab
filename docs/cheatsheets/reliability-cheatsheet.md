# Reliability Engineering — Cheatsheet

[Русская версия](reliability-cheatsheet.ru.md)

## 1. Purpose

Reliability engineering is the practice of designing systems
that behave predictably when failures occur.

This cheatsheet applies to external APIs, databases,
message brokers, background jobs, distributed systems
and LLM integrations.

Reliability is not the absence of failures.
It is the ability to handle failures predictably
and recover from them.

## 2. Fundamental Principles

| Principle | Design question |
|---|---|
| Failure Classification | Do we understand why the operation failed? |
| Deadline | What is the total time budget for the operation? |
| Cancellation Ownership | Who initiated cancellation? |
| Cancellation Propagation | Does cancellation reach external dependencies? |
| Response Validation | Is the received response actually valid? |
| Bounded Retry | Is retry safe, and how many attempts are allowed? |
| Transport vs Operation Success | Did the business operation actually succeed? |
| Recoverability | Can the system process new requests after a failure? |
| Fault Injection | Can we reproduce failures and verify system behavior? |

## 3. Failure Classification

| Failure | Handling strategy | Suggested log level |
|---|---|---|
| Caller cancellation | Stop the operation | Debug |
| Invalid input | Validation result | Debug / Information |
| Expected business rejection | Business result | Information |
| Concurrency conflict | Controlled conflict | Information / Warning |
| Transient connection failure | Bounded retry, if safe | Warning |
| Provider overload | Backoff and bounded retry | Warning |
| Rate limit | Respect Retry-After or defer | Warning |
| Operation timeout | Cancel and return controlled failure | Warning / Error |
| Successful recovery | Return successful result | Information |
| Retry exhaustion | Controlled terminal failure | Error |
| Invalid provider response | Reject invalid response | Error |
| Unknown exception | Global exception handler | Error |
| Unrecoverable application failure | Stop or restart safely | Critical |

Log levels are recommendations, not universal rules.
Adjust them according to business impact, frequency,
service-level objectives and operational requirements.

## 4. Timeout and Cancellation

- Define a total operation deadline.
- Include retries and retry delays in the time budget.
- Distinguish connection timeout from operation timeout.
- Distinguish caller cancellation from timeout.
- Propagate cancellation across application layers.
- Release resources when cancellation occurs.
- Do not retry cancelled operations.
- Do not assume cancellation is instantaneous.
- Do not assume remote computation has stopped
  without evidence.

In .NET, CancellationToken provides cooperative cancellation.
It does not forcibly terminate a running operation.

## 5. Retry Rules

Retry only when:

- The failure is classified as transient.
- The operation can be safely repeated.
- The caller has not cancelled the operation.
- The total deadline has not expired.
- The retry limit has not been reached.

Maximum attempts = 1 + MaxRetries.

Do not retry every exception automatically.

Consider idempotency, duplicate side effects,
unknown operation outcomes and retry amplification
across multiple application layers.

Identical request bodies do not guarantee idempotency.

Streaming retries require an explicit replay or resume
contract. Otherwise, avoid automatic retries.

## 6. Response Validation

A successful transport status does not guarantee
a successful business operation.

Validate:

- HTTP status and content type.
- Serialization and response schema.
- Required fields and semantic constraints.
- Stream completeness and terminal events.
- Business operation outcome.

An HTTP 200 response may contain a business error
or a streaming operation that fails after it starts.

## 7. Exception Handling and Logging

An exception is a technical mechanism.
A failure is a semantic operation outcome.

Do not treat every thrown exception as an
unexpected application failure.

Recommended approach:

1. Classify technical exceptions at integration boundaries.
2. Translate known failures into application-level contracts.
3. Preserve diagnostic information when appropriate.
4. Handle expected failures explicitly.
5. Handle unexpected exceptions at a global boundary.
6. Avoid duplicate logging across application layers.
7. Do not expose internal exception details to clients.

Use structured logging with relevant fields:

- Operation
- Dependency
- ErrorCode
- ExceptionType
- Attempt
- DurationMs
- CancellationSource
- TraceId
- Outcome

Expected cancellation does not normally require
an Error-level stack trace.

Do not globally suppress exception types.
Classify the cause and context first.

## 8. Observability

Logs explain individual events.

Metrics describe system behavior over time.

Traces describe the execution path across components.

Useful metrics:

- Request count and failure rate.
- Request duration.
- Timeout and cancellation count.
- Retry attempts and retry exhaustion.
- Provider availability.
- Active operations and queue depth.
- Resource utilization.

Avoid high-cardinality metric labels such as TraceId
or individual request identifiers.

Do not remove operational evidence simply
to reduce the number of Error-level log entries.

## 9. Fault Injection Checklist

| Scenario | Expected behavior |
|---|---|
| Provider unavailable | Controlled failure |
| Resource or model unavailable | Correct failure classification |
| Timeout before response | Controlled timeout response |
| Timeout after response starts | Protocol-specific terminal failure |
| Caller cancellation | Operation and resource cleanup |
| Invalid response | Controlled validation failure |
| Transient failure | Safe retry and recovery |
| Persistent failure | Bounded retry exhaustion |
| Provider recovery | New requests succeed |
| Concurrent requests | Failure isolation |

Verify actual provider attempts rather than
inferring retry counts from request duration.

Use both real dependencies and controlled test doubles.

A passing negative test means the system handled
the injected failure as expected.

## 10. Additional Resilience Patterns

| Pattern | Purpose |
|---|---|
| Circuit Breaker | Stop repeated calls to a failing dependency |
| Bulkhead | Isolate resource consumption |
| Rate Limiter | Limit request intensity |
| Exponential Backoff | Increase retry intervals |
| Jitter | Avoid synchronized retries |
| Idempotency | Prevent duplicate business effects |
| Transactional Outbox | Persist events atomically with business changes |
| Backpressure | Control producer and consumer throughput |
| Graceful Degradation | Preserve partial functionality |
| Resource Governance | Control CPU, memory, connections and concurrency |
| Health Checks | Assess service readiness and availability |

Select patterns according to actual failure modes.
Do not introduce complexity without a demonstrated need.

## 11. Engineering Checklist

- [ ] Expected failures are classified.
- [ ] Operation deadlines are defined.
- [ ] Cancellation reaches external dependencies.
- [ ] Retries are bounded and safe.
- [ ] Responses are validated.
- [ ] Resources are released.
- [ ] Public error contracts are stable.
- [ ] Internal details are not exposed.
- [ ] Logs are structured and actionable.
- [ ] Metrics and traces support diagnosis.
- [ ] Fault injection tests are reproducible.
- [ ] Recovery is verified.
- [ ] Concurrent operations are isolated where necessary.

## 12. Key Takeaways

> Reliability is predictable behavior under failure.

> HTTP success does not guarantee operation success.

> Cancellation and timeout have different owners.

> Retry is a controlled recovery strategy,
> not a generic exception handler.

> The purpose of logging is to understand system behavior,
> not to record every thrown exception.

## Practical Research

These principles were explored in the Agentic AI Lab
through automated reliability tests and controlled
HTTP fault injection experiments.

The principles are applicable beyond LLM integration.
The experiments validate the implemented scenarios,
not every possible failure of a distributed system.