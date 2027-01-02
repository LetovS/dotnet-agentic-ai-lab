using System.Net;
using System.Text;
using System.Text.Json;

using AgenticAI.Api.Application.Chat.Exceptions;
using AgenticAI.Api.Infrastructure.Ollama;
using AgenticAI.Api.Tests.Fakes;

using Microsoft.Extensions.AI;

using OllamaSharp;
using OllamaSharp.Models.Exceptions;

using Xunit;

namespace AgenticAI.Api.Tests.Infrastructure;

public sealed class OllamaResponseValidationTests
{
    private readonly ITestOutputHelper _output;

    public OllamaResponseValidationTests(
        ITestOutputHelper output)
    {
        _output = output;
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"done":true}""")]
    [InlineData("""{"message":{"role":"assistant","content":"Hello"}}""")]
    public async Task InvalidResponseBody_ThrowsInvalidProviderResponseException(
        string body)
    {
        // Arrange & Act
        var buffered = await ProbeAsync(
            body,
            streaming: false);

        var streamed = await ProbeAsync(
            body,
            streaming: true);

        // Assert
        Assert.IsType<InvalidProviderResponseException>(
            buffered.Error);

        Assert.IsType<InvalidProviderResponseException>(
            streamed.Error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResponseWithoutCompletion_ThrowsInvalidProviderResponseException(
        bool streaming)
    {
        // Arrange
        var body = CreateChunk(
            "Partial response",
            done: false);

        // Act
        var result = await ProbeAsync(
            body,
            streaming);

        // Assert
        Assert.IsType<InvalidProviderResponseException>(
            result.Error);

        Assert.Equal(
            streaming ? "Partial response" : string.Empty,
            result.Text);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ErrorInsideResponseBody_ThrowsProviderException(
        bool streaming,
        bool sendFirstDelta)
    {
        // Arrange
        const string errorBody = """
            {"error":"Simulated inference failure."}
            """;

        var body = sendFirstDelta
            ? CreateChunk("Partial response", done: false)
                + "\n" + errorBody
            : errorBody;

        // Act
        var result = await ProbeAsync(body, streaming);

        // Assert
        var exception = Assert.IsType<ProviderException>(
            result.Error);

        var inner = Assert.IsType<OllamaException>(
            exception.InnerException);

        Assert.Equal(
            "Simulated inference failure.",
            inner.Message);

        Assert.Equal(
            sendFirstDelta ? "Partial response" : string.Empty,
            result.Text);
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("length")]
    [InlineData(null)]
    public async Task CompletedResponse_ReturnsOriginalText(
        string? doneReason)
    {
        // Arrange
        var bufferedBody = CreateChunk(
            "Hello world!",
            done: true,
            doneReason);

        var streamedBody =
            CreateChunk("Hello", done: false) + "\n" +
            CreateChunk(" ", done: false) + "\n" +
            CreateChunk("world!", done: false) + "\n" +
            CreateChunk("", done: true, doneReason);

        // Act
        var buffered = await ProbeAsync(
            bufferedBody,
            streaming: false);

        var streamed = await ProbeAsync(
            streamedBody,
            streaming: true);

        // Assert
        Assert.Null(buffered.Error);
        Assert.Null(streamed.Error);

        Assert.Equal("Hello world!", buffered.Text);
        Assert.Equal("Hello world!", streamed.Text);
    }

    [Fact]
    public async Task Streaming_WhenInvalidJsonFollowsDelta_ThrowsInvalidProviderResponseException()
    {
        // Arrange
        var body =
            CreateChunk("Partial response", done: false) +
            "\n{invalid-json";

        // Act
        var result = await ProbeAsync(
            body,
            streaming: true);

        // Assert
        var exception =
            Assert.IsType<InvalidProviderResponseException>(
                result.Error);

        Assert.IsAssignableFrom<JsonException>(
            exception.InnerException);

        Assert.Equal("Partial response", result.Text);
    }

    [Fact]
    public async Task Streaming_WhenDataFollowsCompletion_ThrowsInvalidProviderResponseException()
    {
        // Arrange
        var body =
            CreateChunk("Hello", done: true, "stop") + "\n" +
            CreateChunk("Unexpected data", done: false);

        // Act
        var result = await ProbeAsync(
            body,
            streaming: true);

        // Assert
        Assert.IsType<InvalidProviderResponseException>(
            result.Error);

        Assert.Equal("Hello", result.Text);
    }

    private static string CreateChunk(
        string text,
        bool done,
        string? doneReason = null)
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
            done_reason = doneReason
        });
    }

    private async Task<(string Text, Exception? Error)> ProbeAsync(
        string body,
        bool streaming)
    {
        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        body,
                        Encoding.UTF8,
                        streaming
                            ? "application/x-ndjson"
                            : "application/json")
                }));

        using var httpClient = new HttpClient(
            new OllamaErrorResponseHandler(handler))
        {
            BaseAddress = new Uri("http://127.0.0.1:11434"),

            Timeout = Timeout.InfiniteTimeSpan
        };

        using var chatClient = OllamaChatClientPipeline.Create(
            new OllamaApiClient(httpClient, "qwen2.5:3b"),
            contextLength: 4096);

        var cancellationToken =
            TestContext.Current.CancellationToken;

        var text = new StringBuilder();

        var exception = await Record.ExceptionAsync(async () =>
        {
            if (streaming)
            {
                await foreach (var update in chatClient
                    .GetStreamingResponseAsync(
                        "Hello",
                        cancellationToken: cancellationToken))
                {
                    text.Append(update.Text);
                }
            }
            else
            {
                var response = await chatClient.GetResponseAsync(
                    "Hello",
                    cancellationToken: cancellationToken);

                text.Append(response.Text);
            }
        });

        _output.WriteLine($"Streaming: {streaming}");
        _output.WriteLine($"Response body: '{body}'");

        _output.WriteLine(
            exception?.ToString() ?? "No exception.");

        return (text.ToString(), exception);
    }
}
