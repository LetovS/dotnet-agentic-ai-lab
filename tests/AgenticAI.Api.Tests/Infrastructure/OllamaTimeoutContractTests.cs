using System.Net;
using System.Text;

using AgenticAI.Api.Application.Chat.Exceptions;
using AgenticAI.Api.Infrastructure.Ollama;
using AgenticAI.Api.Tests.Fakes;

using Microsoft.Extensions.AI;

using OllamaSharp;

using Xunit;

namespace AgenticAI.Api.Tests.Infrastructure;

public sealed class OllamaTimeoutContractTests
{
    private static readonly TimeSpan _testGuard =
        TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequestTimeout_WhenProviderDoesNotRespond_ThrowsProviderTimeoutException(
        bool streaming)
    {
        // Arrange
        var attempts = 0;

        var handler = new ScriptedOllamaHttpMessageHandler(
            async (_, cancellationToken) =>
            {
                if (Interlocked.Increment(ref attempts) == 1)
                {
                    await Task.Delay(
                        Timeout.InfiniteTimeSpan,
                        cancellationToken);
                }

                return CreateSuccessfulResponse();
            });

        using var httpClient = CreateHttpClient(handler);

        using var chatClient = OllamaChatClientPipeline.Create(
            new OllamaApiClient(httpClient, "qwen2.5:3b"),
            contextLength: 4096,
            requestTimeout: TimeSpan.FromSeconds(1));

        var cancellationToken =
            TestContext.Current.CancellationToken;

        // Act
        var exception =
            await Assert.ThrowsAsync<ProviderTimeoutException>(
                () => ExecuteAsync(
                        chatClient,
                        streaming,
                        cancellationToken)
                    .WaitAsync(_testGuard, cancellationToken));

        var recoveredResponse = await ExecuteAsync(
                chatClient,
                streaming,
                cancellationToken)
            .WaitAsync(_testGuard, cancellationToken);

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(
            exception.InnerException);

        Assert.Equal("Recovered response", recoveredResponse);
        Assert.Equal(2, handler.RequestCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClientCancellation_WhenRequestIsRunning_IsNotMappedToTimeout(
        bool streaming)
    {
        // Arrange
        var requestStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var handler = new ScriptedOllamaHttpMessageHandler(
            async (_, cancellationToken) =>
            {
                requestStarted.TrySetResult();

                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    cancellationToken);

                return CreateSuccessfulResponse();
            });

        using var httpClient = CreateHttpClient(handler);

        using var chatClient = OllamaChatClientPipeline.Create(
            new OllamaApiClient(httpClient, "qwen2.5:3b"),
            contextLength: 4096,
            requestTimeout: TimeSpan.FromSeconds(30));

        var testToken =
            TestContext.Current.CancellationToken;

        using var cancellationSource =
            CancellationTokenSource.CreateLinkedTokenSource(
                testToken);

        // Act
        var operation = ExecuteAsync(
            chatClient,
            streaming,
            cancellationSource.Token);

        await requestStarted.Task.WaitAsync(
            _testGuard,
            testToken);

        cancellationSource.Cancel();

        var exception =
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => operation.WaitAsync(
                    _testGuard,
                    testToken));

        // Assert
        Assert.Equal(
            cancellationSource.Token,
            exception.CancellationToken);

        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClientCancellation_WhenAlreadyCancelled_DoesNotCallProvider(
        bool streaming)
    {
        // Arrange
        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                CreateSuccessfulResponse()));

        using var httpClient = CreateHttpClient(handler);

        using var chatClient = OllamaChatClientPipeline.Create(
            new OllamaApiClient(httpClient, "qwen2.5:3b"),
            contextLength: 4096);

        using var cancellationSource =
            new CancellationTokenSource();

        cancellationSource.Cancel();

        // Act
        var exception =
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => ExecuteAsync(
                    chatClient,
                    streaming,
                    cancellationSource.Token));

        // Assert
        Assert.Equal(
            cancellationSource.Token,
            exception.CancellationToken);

        Assert.Equal(0, handler.RequestCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConnectTimeout_WhenConnectionCannotBeEstablished_ThrowsProviderTimeoutException(
        bool streaming)
    {
        // Arrange
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,

            ConnectTimeout = TimeSpan.FromSeconds(1),

            ConnectCallback = async (_, cancellationToken) =>
            {
                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    cancellationToken);

                throw new InvalidOperationException(
                    "The connection must have been cancelled.");
            }
        };

        using var httpClient = CreateHttpClient(handler);

        using var chatClient = OllamaChatClientPipeline.Create(
            new OllamaApiClient(httpClient, "qwen2.5:3b"),
            contextLength: 4096,
            requestTimeout: TimeSpan.FromSeconds(30));

        var cancellationToken =
            TestContext.Current.CancellationToken;

        // Act
        var exception =
            await Assert.ThrowsAsync<ProviderTimeoutException>(
                () => ExecuteAsync(
                        chatClient,
                        streaming,
                        cancellationToken)
                    .WaitAsync(_testGuard, cancellationToken));

        // Assert
        var cancellationException =
            Assert.IsAssignableFrom<OperationCanceledException>(
                exception.InnerException);

        Assert.IsType<TimeoutException>(
            cancellationException.InnerException);
    }

    private static HttpClient CreateHttpClient(
        HttpMessageHandler handler)
    {
        return new HttpClient(handler)
        {
            BaseAddress = new Uri("http://127.0.0.1:11434"),

            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    private static HttpResponseMessage CreateSuccessfulResponse()
    {
        const string responseJson = """
            {
                "model": "qwen2.5:3b",
                "created_at": "2027-01-02T10:00:00Z",
                "message": {
                    "role": "assistant",
                    "content": "Recovered response"
                },
                "done": true,
                "done_reason": "stop"
            }
            """;

        var responseBody = responseJson
            .ReplaceLineEndings(string.Empty);

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                responseBody + "\n",
                Encoding.UTF8,
                "application/json")
        };
    }

    private static async Task<string> ExecuteAsync(
        IChatClient chatClient,
        bool streaming,
        CancellationToken cancellationToken)
    {
        if (!streaming)
        {
            var response = await chatClient.GetResponseAsync(
                "Hello",
                cancellationToken: cancellationToken);

            return response.Text;
        }

        var builder = new StringBuilder();

        await foreach (var update in chatClient
            .GetStreamingResponseAsync(
                "Hello",
                cancellationToken: cancellationToken))
        {
            builder.Append(update.Text);
        }

        return builder.ToString();
    }
}
