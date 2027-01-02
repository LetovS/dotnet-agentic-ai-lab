using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

using AgenticAI.Api.Application.Chat.Exceptions;
using AgenticAI.Api.Infrastructure.Ollama;
using AgenticAI.Api.Tests.Fakes;

using Microsoft.Extensions.AI;

using OllamaSharp;

using Xunit;

namespace AgenticAI.Api.Tests.Infrastructure;

public sealed class OllamaRetryContractTests
{
    private static readonly TimeSpan _testGuard =
        TimeSpan.FromSeconds(10);

    private static HttpResponseMessage CreateResponse(
        HttpStatusCode statusCode,
        string body,
        string contentType = "application/json")
    {
        return new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(
                body,
                Encoding.UTF8,
                contentType)
        };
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

    private static HttpResponseMessage CreateSuccessfulResponse()
    {
        return CreateResponse(
            HttpStatusCode.OK,
            CreateChunk("Recovered response", done: true));
    }

    private static HttpResponseMessage CreateOverloadedResponse()
    {
        return CreateResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"error":"server is overloaded"}""");
    }

    private static HttpRequestException CreateConnectionRefusedException()
    {
        return new HttpRequestException(
            HttpRequestError.ConnectionError,
            "Connection refused.",
            new SocketException(
                (int)SocketError.ConnectionRefused));
    }

    private static async Task<(string Text, Exception? Error)>
        ProbeAsync(
            ScriptedOllamaHttpMessageHandler handler,
            bool streaming = false,
            int maxRetries = 1,
            TimeSpan? requestTimeout = null,
            TimeSpan? retryDelay = null,
            CancellationToken? callerToken = null)
    {
        using var httpClient = new HttpClient(
            new OllamaErrorResponseHandler(handler))
        {
            BaseAddress = new Uri(
                "http://127.0.0.1:11434"),

            Timeout = Timeout.InfiniteTimeSpan
        };

        using var chatClient = OllamaChatClientPipeline.Create(
            new OllamaApiClient(httpClient, "qwen2.5:3b"),
            contextLength: 4096,
            requestTimeout: requestTimeout,
            maxRetries: maxRetries,
            retryDelay: retryDelay ??
                TimeSpan.FromMilliseconds(10));

        var testToken =
            TestContext.Current.CancellationToken;

        var cancellationToken =
            callerToken ?? testToken;

        var text = new StringBuilder();

        var options = new ChatOptions
        {
            Temperature = 0.2f
        };

        async Task ConsumeAsync()
        {
            if (streaming)
            {
                await foreach (var update in chatClient
                    .GetStreamingResponseAsync(
                        "Hello",
                        options,
                        cancellationToken))
                {
                    text.Append(update.Text);
                }
            }
            else
            {
                var response = await chatClient.GetResponseAsync(
                    "Hello",
                    options,
                    cancellationToken);

                text.Append(response.Text);
            }
        }

        var error = await Record.ExceptionAsync(
            () => ConsumeAsync().WaitAsync(
                _testGuard,
                testToken));

        return (text.ToString(), error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Buffered_WhenTransientFailureIsFollowedBySuccess_ReturnsResponse(
        bool connectionRefused)
    {
        // Arrange
        var attempts = 0;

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
                    if (connectionRefused)
                    {
                        throw CreateConnectionRefusedException();
                    }

                    return CreateOverloadedResponse();
                }

                return CreateSuccessfulResponse();
            });

        // Act
        var result = await ProbeAsync(handler);

        // Assert
        Assert.Null(result.Error);
        Assert.Equal("Recovered response", result.Text);

        Assert.Equal(2, handler.RequestCount);
        Assert.Equal(2, requestBodies.Count);

        Assert.Equal(
            requestBodies[0],
            requestBodies[1]);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    public async Task Buffered_WhenProviderRemainsOverloaded_RespectsMaxRetries(
        int maxRetries,
        int expectedAttempts)
    {
        // Arrange
        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateOverloadedResponse()));

        // Act
        var result = await ProbeAsync(
            handler,
            maxRetries: maxRetries);

        // Assert
        var exception = Assert.IsType<ProviderOverloadedException>(
            result.Error);

        var inner = Assert.IsType<HttpRequestException>(
            exception.InnerException);

        Assert.Equal(
            HttpStatusCode.ServiceUnavailable,
            inner.StatusCode);

        Assert.Empty(result.Text);

        Assert.Equal(
            expectedAttempts,
            handler.RequestCount);
    }

    [Theory]
    [InlineData(
    HttpStatusCode.BadRequest,
    typeof(ProviderException))]
    [InlineData(
    HttpStatusCode.NotFound,
    typeof(ModelUnavailableException))]
    [InlineData(
    HttpStatusCode.TooManyRequests,
    typeof(ProviderOverloadedException))]
    [InlineData(
    HttpStatusCode.InternalServerError,
    typeof(ProviderException))]
    public async Task Buffered_WhenHttpFailureIsNotRetryable_DoesNotRetry(
        HttpStatusCode statusCode,
        Type expectedExceptionType)
    {
        // Arrange
        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateResponse(
                    statusCode,
                    """{"error":"Simulated failure."}""")));

        // Act
        var result = await ProbeAsync(
            handler,
            maxRetries: 2);

        // Assert
        Assert.NotNull(result.Error);

        Assert.Equal(
            expectedExceptionType,
            result.Error.GetType());

        Assert.Equal(1, handler.RequestCount);
        Assert.Empty(result.Text);
    }

    [Theory]
    [InlineData(
    HttpRequestError.ConnectionError,
    typeof(ProviderUnavailableException))]
    [InlineData(
    HttpRequestError.NameResolutionError,
    typeof(ProviderUnavailableException))]
    [InlineData(
    HttpRequestError.ResponseEnded,
    typeof(ProviderException))]
    public async Task Buffered_WhenTransportFailureIsNotConfirmedRefusal_DoesNotRetry(
        HttpRequestError requestError,
        Type expectedExceptionType)
    {
        // Arrange
        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromException<HttpResponseMessage>(
                new HttpRequestException(
                    requestError,
                    "Simulated transport failure.")));

        // Act
        var result = await ProbeAsync(
            handler,
            maxRetries: 2);

        // Assert
        Assert.NotNull(result.Error);

        Assert.Equal(
            expectedExceptionType,
            result.Error.GetType());

        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData("{invalid-json")]
    [InlineData(
    """
    {"model":"qwen2.5:3b","message":{"role":"assistant","content":"Partial response"},"done":false}
    """)]
    public async Task Buffered_WhenProviderResponseIsInvalid_DoesNotRetry(
        string body)
    {
        // Arrange
        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateResponse(
                    HttpStatusCode.OK,
                    body)));

        // Act
        var result = await ProbeAsync(
            handler,
            maxRetries: 2);

        // Assert
        Assert.IsType<InvalidProviderResponseException>(
            result.Error);

        Assert.Equal(1, handler.RequestCount);
        Assert.Empty(result.Text);
    }

    [Fact]
    public async Task Streaming_WhenProviderIsOverloaded_DoesNotRetry()
    {
        // Arrange
        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateOverloadedResponse()));

        // Act
        var result = await ProbeAsync(
            handler,
            streaming: true,
            maxRetries: 2);

        // Assert
        Assert.IsType<ProviderOverloadedException>(
            result.Error);

        Assert.Empty(result.Text);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task Streaming_WhenFailureOccursAfterFirstDelta_DoesNotRetry()
    {
        // Arrange
        var body =
            CreateChunk(
                "Partial response",
                done: false) +
            "\n" +
            """{"error":"Simulated inference failure."}""";

        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateResponse(
                    HttpStatusCode.OK,
                    body,
                    "application/x-ndjson")));

        // Act
        var result = await ProbeAsync(
            handler,
            streaming: true,
            maxRetries: 2);

        // Assert
        Assert.IsType<ProviderException>(
            result.Error);

        Assert.Equal(
            "Partial response",
            result.Text);

        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task Buffered_WhenTimeoutExpiresDuringRetryDelay_DoesNotStartNextAttempt()
    {
        // Arrange
        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateOverloadedResponse()));

        // Act
        var result = await ProbeAsync(
            handler,
            maxRetries: 2,
            requestTimeout: TimeSpan.FromSeconds(1),
            retryDelay: TimeSpan.FromSeconds(5));

        // Assert
        Assert.IsType<ProviderTimeoutException>(
            result.Error);

        Assert.Equal(1, handler.RequestCount);
        Assert.Empty(result.Text);
    }

    [Fact]
    public async Task Buffered_WhenCallerCancelsAfterFirstAttempt_DoesNotRetry()
    {
        // Arrange
        var firstAttempt = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) =>
            {
                firstAttempt.TrySetResult();

                return Task.FromResult(
                    CreateOverloadedResponse());
            });

        var testToken =
            TestContext.Current.CancellationToken;

        using var callerSource =
            CancellationTokenSource.CreateLinkedTokenSource(
                testToken);

        // Act
        var operation = ProbeAsync(
            handler,
            maxRetries: 2,
            requestTimeout: TimeSpan.FromSeconds(30),
            retryDelay: TimeSpan.FromSeconds(5),
            callerToken: callerSource.Token);

        await firstAttempt.Task.WaitAsync(
            _testGuard,
            testToken);

        callerSource.Cancel();

        var result = await operation.WaitAsync(
            _testGuard,
            testToken);

        // Assert
        var exception =
            Assert.IsAssignableFrom<OperationCanceledException>(
                result.Error);

        Assert.Equal(
            callerSource.Token,
            exception.CancellationToken);

        Assert.Equal(1, handler.RequestCount);
    }
}
