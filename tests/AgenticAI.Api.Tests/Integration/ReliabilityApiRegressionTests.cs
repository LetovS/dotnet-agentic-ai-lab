using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using AgenticAI.Api.Tests.Fakes;
using AgenticAI.Api.Tests.Infrastructure;

using Xunit;

namespace AgenticAI.Api.Tests.Integration;

public sealed class ReliabilityApiRegressionTests
{
    private const string CHAT = "/api/chat";

    private const string CONVERSATION =
        "/api/chat/conversation";

    private const string CHAT_STREAM =
        "/api/chat/stream";

    private const string CONVERSATION_STREAM =
        "/api/chat/conversation/stream";

    private const string TEST_RESPONSE =
        "Recovered response";

    private const string PRIVATE_MESSAGE =
        "Private upstream diagnostic information.";

    private static CancellationTokenSource CreateTestTimeout()
    {
        var source =
            CancellationTokenSource.CreateLinkedTokenSource(
                TestContext.Current.CancellationToken);

        source.CancelAfter(TimeSpan.FromSeconds(30));

        return source;
    }

    private static bool IsStreaming(string endpoint)
    {
        return endpoint.EndsWith(
            "/stream",
            StringComparison.Ordinal);
    }

    private static HttpRequestMessage CreateRequest(
        string endpoint,
        string message)
    {
        object payload = endpoint.Contains(
            "/conversation",
            StringComparison.Ordinal)
            ? new
            {
                messages = new[]
                {
                    new
                    {
                        role = "user",
                        content = message
                    }
                }
            }
            : new
            {
                message
            };

        var request = new HttpRequestMessage(
            HttpMethod.Post,
            endpoint)
        {
            Content = JsonContent.Create(payload)
        };

        request.Headers.Accept.ParseAdd(
            IsStreaming(endpoint)
                ? "text/event-stream"
                : "application/json");

        return request;
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        string endpoint,
        CancellationToken cancellationToken,
        string message = "Hello")
    {
        using var request = CreateRequest(
            endpoint,
            message);

        return await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
    }

    private static string CreateChunk(
        string text,
        bool done)
    {
        return JsonSerializer.Serialize(new
        {
            model = "qwen2.5:3b",
            created_at = "2027-01-02T10:00:00Z",
            message = new
            {
                role = "assistant",
                content = text
            },
            done,
            done_reason = done ? "stop" : null
        });
    }

    private static HttpResponseMessage CreateResponse(
        HttpStatusCode statusCode,
        string body,
        bool streaming = false)
    {
        return new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(
                body,
                Encoding.UTF8,
                streaming
                    ? "application/x-ndjson"
                    : "application/json")
        };
    }

    private static HttpResponseMessage CreateSuccessfulResponse(
        bool streaming = false)
    {
        return CreateResponse(
            HttpStatusCode.OK,
            CreateChunk(TEST_RESPONSE, done: true) + "\n",
            streaming);
    }

    private static HttpResponseMessage CreateOverloadedResponse()
    {
        return CreateResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"error":"server is overloaded"}""");
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedCode,
        CancellationToken cancellationToken)
    {
        Assert.Equal(expectedStatus, response.StatusCode);

        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync(
            cancellationToken);

        using var document = JsonDocument.Parse(body);

        var problem = document.RootElement;

        Assert.Equal(
            (int)expectedStatus,
            problem.GetProperty("status").GetInt32());

        Assert.Equal(
            expectedCode,
            problem.GetProperty("code").GetString());

        Assert.False(
            string.IsNullOrWhiteSpace(
                problem.GetProperty("traceId").GetString()));

        Assert.False(
            problem.TryGetProperty("stackTrace", out _));

        Assert.DoesNotContain(PRIVATE_MESSAGE, body);
    }

    private static async Task<List<(string Name, JsonElement Data)>>
        ReadEventsAsync(
            HttpResponseMessage response,
            CancellationToken cancellationToken)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Equal(
            "text/event-stream",
            response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync(
            cancellationToken);

        using var reader = new StringReader(body);

        const string EVENT_PREFIX = "event: ";
        const string DATA_PREFIX = "data: ";

        var events = new List<(string Name, JsonElement Data)>();

        while (reader.ReadLine() is { } eventLine)
        {
            Assert.StartsWith(EVENT_PREFIX, eventLine);

            var dataLine = reader.ReadLine();

            Assert.NotNull(dataLine);
            Assert.StartsWith(DATA_PREFIX, dataLine);

            Assert.Equal(
                string.Empty,
                reader.ReadLine());

            using var document = JsonDocument.Parse(
                dataLine[DATA_PREFIX.Length..]);

            events.Add((
                eventLine[EVENT_PREFIX.Length..],
                document.RootElement.Clone()));
        }

        return events;
    }

    private static async Task AssertSuccessAsync(
        HttpResponseMessage response,
        string endpoint,
        CancellationToken cancellationToken)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        if (IsStreaming(endpoint))
        {
            var events = await ReadEventsAsync(
                response,
                cancellationToken);

            Assert.Equal(
                new[] { "delta", "completed" },
                events.Select(item => item.Name).ToArray());

            Assert.Equal(
                TEST_RESPONSE,
                events[0].Data.GetProperty("text").GetString());

            return;
        }

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(
                cancellationToken));

        Assert.Equal(
            TEST_RESPONSE,
            document.RootElement
                .GetProperty("response")
                .GetString());
    }

    private static void AssertSseError(
        JsonElement error,
        string expectedCode)
    {
        Assert.Equal(
            expectedCode,
            error.GetProperty("code").GetString());

        Assert.False(
            string.IsNullOrWhiteSpace(
                error.GetProperty("message").GetString()));

        Assert.False(
            string.IsNullOrWhiteSpace(
                error.GetProperty("traceId").GetString()));

        Assert.False(
            error.TryGetProperty("stackTrace", out _));

        Assert.DoesNotContain(
            PRIVATE_MESSAGE,
            error.GetRawText());
    }

    [Theory]
    [InlineData(CHAT, 0)]
    [InlineData(CHAT, 1)]
    [InlineData(CONVERSATION, 1)]
    [InlineData(CHAT_STREAM, 1)]
    [InlineData(CONVERSATION_STREAM, 1)]
    public async Task Post_WhenProviderRecoversAfterOverload_RespectsRetryPolicy(
        string endpoint,
    int maxRetries)
    {
        // Arrange
        using var source = CreateTestTimeout();

        var attempts = 0;

        var streaming = IsStreaming(endpoint);

        var requestBodies = new List<string>();

        var handler = new ScriptedOllamaHttpMessageHandler(
            async (request, cancellationToken) =>
            {
                Assert.NotNull(request.Content);

                requestBodies.Add(
                    await request.Content.ReadAsStringAsync(
                        cancellationToken));

                if (Interlocked.Increment(ref attempts) == 1)
                {
                    return CreateOverloadedResponse();
                }

                return CreateSuccessfulResponse(streaming);
            });

        using var factory = new ReliabilityApiFactory(
            handler,
            maxRetries: maxRetries);

        using var client = factory.CreateClient();

        // Act
        using var response = await SendAsync(
            client,
            endpoint,
            source.Token);

        // Assert
        var expectAutomaticRetry =
            !streaming && maxRetries > 0;

        if (expectAutomaticRetry)
        {
            await AssertSuccessAsync(
                response,
                endpoint,
                source.Token);

            Assert.Equal(2, handler.RequestCount);
        }
        else
        {
            await AssertProblemAsync(
                response,
                HttpStatusCode.ServiceUnavailable,
                "provider_overloaded",
                source.Token);

            Assert.Equal(1, handler.RequestCount);

            using var recovered = await SendAsync(
                client,
                endpoint,
                source.Token);

            await AssertSuccessAsync(
                recovered,
                endpoint,
                source.Token);
        }

        Assert.Equal(2, handler.RequestCount);

        Assert.Equal(2, requestBodies.Count);

        Assert.Equal(
            requestBodies[0],
            requestBodies[1]);

        using var document = JsonDocument.Parse(
            requestBodies[0]);

        Assert.Equal(
            8192,
            document.RootElement
                .GetProperty("options")
                .GetProperty("num_ctx")
                .GetInt32());
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    public async Task Buffered_WhenProviderRemainsOverloaded_UsesConfiguredRetryLimit(
        int maxRetries,
        int expectedAttempts)
    {
        // Arrange
        using var source = CreateTestTimeout();

        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateOverloadedResponse()));

        using var factory = new ReliabilityApiFactory(
            handler,
            maxRetries: maxRetries);

        using var client = factory.CreateClient();

        // Act
        using var response = await SendAsync(
            client,
            CHAT,
            source.Token);

        // Assert
        await AssertProblemAsync(
            response,
            HttpStatusCode.ServiceUnavailable,
            "provider_overloaded",
            source.Token);

        Assert.Equal(
            expectedAttempts,
            handler.RequestCount);
    }

    [Theory]
    [InlineData(CHAT, "Development")]
    [InlineData(CHAT, "Production")]
    [InlineData(CHAT_STREAM, "Development")]
    [InlineData(CHAT_STREAM, "Production")]
    public async Task Post_WhenModelIsMissing_ReturnsServiceUnavailable(
        string endpoint,
        string environment)
    {
        // Arrange
        using var source = CreateTestTimeout();

        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateResponse(
                    HttpStatusCode.NotFound,
                    JsonSerializer.Serialize(new
                    {
                        error = PRIVATE_MESSAGE
                    }))));

        using var factory = new ReliabilityApiFactory(
            handler,
            maxRetries: 2,
            environment: environment);

        using var client = factory.CreateClient();

        // Act
        using var response = await SendAsync(
            client,
            endpoint,
            source.Token);

        // Assert
        await AssertProblemAsync(
            response,
            HttpStatusCode.ServiceUnavailable,
            "model_unavailable",
            source.Token);

        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData(CHAT)]
    [InlineData(CONVERSATION)]
    [InlineData(CHAT_STREAM)]
    [InlineData(CONVERSATION_STREAM)]
    public async Task Post_WhenResponseIsIncomplete_ReportsInvalidProviderResponse(
        string endpoint)
    {
        // Arrange
        using var source = CreateTestTimeout();

        var streaming = IsStreaming(endpoint);

        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateResponse(
                    HttpStatusCode.OK,
                    CreateChunk(
                        "Partial response",
                        done: false) + "\n",
                    streaming)));

        using var factory = new ReliabilityApiFactory(
            handler,
            maxRetries: 2);

        using var client = factory.CreateClient();

        // Act
        using var response = await SendAsync(
            client,
            endpoint,
            source.Token);

        // Assert
        if (streaming)
        {
            var events = await ReadEventsAsync(
                response,
                source.Token);

            Assert.Equal(
                new[] { "delta", "error" },
                events.Select(item => item.Name).ToArray());

            Assert.Equal(
                "Partial response",
                events[0].Data.GetProperty("text").GetString());

            AssertSseError(
                events[^1].Data,
                "invalid_provider_response");
        }
        else
        {
            await AssertProblemAsync(
                response,
                HttpStatusCode.BadGateway,
                "invalid_provider_response",
                source.Token);
        }

        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData(CHAT_STREAM)]
    [InlineData(CONVERSATION_STREAM)]
    public async Task Streaming_WhenProviderReportsErrorAfterDelta_ReturnsSanitizedError(
        string endpoint)
    {
        // Arrange
        using var source = CreateTestTimeout();

        var body =
            CreateChunk("Partial response", done: false) +
            "\n" +
            JsonSerializer.Serialize(new
            {
                error = PRIVATE_MESSAGE
            }) +
            "\n";

        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateResponse(
                    HttpStatusCode.OK,
                    body,
                    streaming: true)));

        using var factory = new ReliabilityApiFactory(
            handler,
            maxRetries: 2);

        using var client = factory.CreateClient();

        // Act
        using var response = await SendAsync(
            client,
            endpoint,
            source.Token);

        // Assert
        var events = await ReadEventsAsync(
            response,
            source.Token);

        Assert.Equal(
            new[] { "delta", "error" },
            events.Select(item => item.Name).ToArray());

        Assert.Equal(
            "Partial response",
            events[0].Data.GetProperty("text").GetString());

        AssertSseError(
            events[^1].Data,
            "provider_error");

        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData(CHAT)]
    [InlineData(CONVERSATION)]
    [InlineData(CHAT_STREAM)]
    [InlineData(CONVERSATION_STREAM)]
    public async Task Post_WhenRequestIsInvalid_DoesNotCallProvider(
        string endpoint)
    {
        // Arrange
        using var source = CreateTestTimeout();

        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateSuccessfulResponse(
                    IsStreaming(endpoint))));

        using var factory = new ReliabilityApiFactory(handler);

        using var client = factory.CreateClient();

        // Act
        using var response = await SendAsync(
            client,
            endpoint,
            source.Token,
            message: " ");

        // Assert
        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);

        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task Buffered_WhenDeadlineExpiresDuringRetryDelay_ReturnsGatewayTimeout()
    {
        // Arrange
        using var source = CreateTestTimeout();

        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateOverloadedResponse()));

        using var factory = new ReliabilityApiFactory(
            handler,
            maxRetries: 2,
            requestTimeoutSeconds: 2,
            retryDelayMilliseconds: 5000);

        using var client = factory.CreateClient();

        // Act
        using var response = await SendAsync(
            client,
            CHAT,
            source.Token);

        // Assert
        await AssertProblemAsync(
            response,
            HttpStatusCode.GatewayTimeout,
            "provider_timeout",
            source.Token);

        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData(CHAT_STREAM, false)]
    [InlineData(CHAT_STREAM, true)]
    [InlineData(CONVERSATION_STREAM, false)]
    [InlineData(CONVERSATION_STREAM, true)]
    public async Task Streaming_WhenResponseBodyStalls_ReturnsTimeoutAndRecovers(
        string endpoint,
        bool sendFirstDelta)
    {
        // Arrange
        using var source = CreateTestTimeout();

        var prefix = sendFirstDelta
            ? CreateChunk(
                "Partial response",
                done: false) + "\n"
            : string.Empty;

        using var body = new StallingResponseStream(prefix);

        var attempts = 0;

        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) =>
            {
                if (Interlocked.Increment(ref attempts) == 1)
                {
                    var content = new StreamContent(body);

                    content.Headers.ContentType =
                        new MediaTypeHeaderValue(
                            "application/x-ndjson");

                    return Task.FromResult(
                        new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = content
                        });
                }

                return Task.FromResult(
                    CreateSuccessfulResponse(streaming: true));
            });

        using var factory = new ReliabilityApiFactory(
            handler,
            maxRetries: 2,
            requestTimeoutSeconds: 2);

        using var client = factory.CreateClient();

        try
        {
            // Act
            using var response = await SendAsync(
                client,
                endpoint,
                source.Token);

            // Assert
            if (sendFirstDelta)
            {
                var events = await ReadEventsAsync(
                    response,
                    source.Token);

                Assert.Equal(
                    new[] { "delta", "error" },
                    events.Select(item => item.Name).ToArray());

                Assert.Equal(
                    "Partial response",
                    events[0].Data.GetProperty("text").GetString());

                AssertSseError(
                    events[^1].Data,
                    "provider_timeout");
            }
            else
            {
                await AssertProblemAsync(
                    response,
                    HttpStatusCode.GatewayTimeout,
                    "provider_timeout",
                    source.Token);
            }

            Assert.True(body.ReadBlocked.IsCompletedSuccessfully);

            Assert.True(body.ReadWasCancelled);

            Assert.True(body.IsDisposed);

            Assert.Equal(1, handler.RequestCount);

            using var recovered = await SendAsync(
                client,
                endpoint,
                source.Token);

            await AssertSuccessAsync(
                recovered,
                endpoint,
                source.Token);

            Assert.Equal(2, handler.RequestCount);
        }
        finally
        {
            body.Release();
        }
    }

    [Fact]
    public async Task ConcurrentRequests_WhenOneCallerCancels_OtherRequestCompletes()
    {
        // Arrange
        using var source = CreateTestTimeout();

        using var firstSource =
            CancellationTokenSource.CreateLinkedTokenSource(
                source.Token);

        var firstStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var firstStopped = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var secondStarted =
            new TaskCompletionSource<CancellationToken>(
                TaskCreationOptions.RunContinuationsAsynchronously);

        var releaseSecond = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var handler = new ScriptedOllamaHttpMessageHandler(
            async (request, cancellationToken) =>
            {
                Assert.NotNull(request.Content);

                using var document = JsonDocument.Parse(
                    await request.Content.ReadAsStringAsync(
                        cancellationToken));

                var message = document.RootElement
                    .GetProperty("messages")[0]
                    .GetProperty("content")
                    .GetString();

                if (message == "Cancel me")
                {
                    firstStarted.TrySetResult();

                    try
                    {
                        await Task.Delay(
                            Timeout.InfiniteTimeSpan,
                            cancellationToken);

                        throw new InvalidOperationException(
                            "Expected cancellation.");
                    }
                    finally
                    {
                        firstStopped.TrySetResult(
                            cancellationToken.IsCancellationRequested);
                    }
                }

                if (message == "Keep me")
                {
                    secondStarted.TrySetResult(
                        cancellationToken);

                    await releaseSecond.Task.WaitAsync(
                        cancellationToken);

                    return CreateSuccessfulResponse();
                }

                throw new InvalidOperationException(
                    "Unexpected test request.");
            });

        using var factory = new ReliabilityApiFactory(
            handler,
            maxRetries: 2,
            requestTimeoutSeconds: 60);

        using var client = factory.CreateClient();

        Task<HttpResponseMessage>? secondOperation = null;

        // Act
        var firstOperation = SendAsync(
            client,
            CHAT,
            firstSource.Token,
            message: "Cancel me");

        try
        {
            await firstStarted.Task.WaitAsync(
                source.Token);

            secondOperation = SendAsync(
                client,
                CHAT,
                source.Token,
                message: "Keep me");

            var secondToken = await secondStarted.Task.WaitAsync(
                source.Token);

            firstSource.Cancel();

            var firstCancelled =
                await firstStopped.Task.WaitAsync(source.Token);

            // Assert
            Assert.True(firstCancelled);

            Assert.False(secondToken.IsCancellationRequested);

            Assert.False(secondOperation.IsCompleted);

            releaseSecond.TrySetResult();

            using var secondResponse =
                await secondOperation.WaitAsync(source.Token);

            await AssertSuccessAsync(
                secondResponse,
                CHAT,
                source.Token);

            try
            {
                using var cancelledResponse =
                    await firstOperation.WaitAsync(source.Token);

                Assert.Equal(
                    499,
                    (int)cancelledResponse.StatusCode);
            }
            catch (OperationCanceledException)
                when (firstSource.IsCancellationRequested &&
                      !source.IsCancellationRequested)
            {
                // The caller cancelled before receiving
                // an HTTP response.
            }

            Assert.Equal(2, handler.RequestCount);
        }
        finally
        {
            firstSource.Cancel();

            releaseSecond.TrySetResult();

            await ObserveAndDisposeAsync(firstOperation);

            await ObserveAndDisposeAsync(secondOperation);
        }
    }

    private static async Task ObserveAndDisposeAsync(
        Task<HttpResponseMessage>? operation)
    {
        if (operation is null)
        {
            return;
        }

        _ = await Record.ExceptionAsync(async () =>
        {
            using var response = await operation.WaitAsync(
                TimeSpan.FromSeconds(5));
        });
    }


}
