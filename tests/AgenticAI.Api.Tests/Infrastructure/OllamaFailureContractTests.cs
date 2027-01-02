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

public sealed class OllamaFailureContractTests
{
    private readonly ITestOutputHelper _output;

    public OllamaFailureContractTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Theory]
    [InlineData(
        HttpStatusCode.BadRequest,
        "invalid request",
        typeof(ProviderException),
        typeof(OllamaException))]
    [InlineData(
        HttpStatusCode.NotFound,
        "model 'missing-model' not found",
        typeof(ModelUnavailableException),
        typeof(HttpRequestException))]
    [InlineData(
        HttpStatusCode.TooManyRequests,
        "too many requests",
        typeof(ProviderOverloadedException),
        typeof(HttpRequestException))]
    [InlineData(
        HttpStatusCode.ServiceUnavailable,
        "server is overloaded",
        typeof(ProviderOverloadedException),
        typeof(HttpRequestException))]
    [InlineData(
        HttpStatusCode.InternalServerError,
        "internal server error",
        typeof(ProviderException),
        typeof(HttpRequestException))]
    public async Task HttpFailure_IsMappedToLlmException(
        HttpStatusCode statusCode,
        string errorMessage,
        Type expectedExceptionType,
        Type expectedInnerExceptionType)
    {
        // Arrange
        var responseBody = JsonSerializer.Serialize(
            new { error = errorMessage });

        HttpMessageHandler CreateHandler()
        {
            return new ScriptedOllamaHttpMessageHandler(
                (_, _) => Task.FromResult(
                    new HttpResponseMessage(statusCode)
                    {
                        Content = new StringContent(
                            responseBody,
                            Encoding.UTF8,
                            "application/json")
                    }));
        }

        // Act
        var bufferedException = await ProbeAsync(
            CreateHandler(),
            streaming: false);

        var streamingException = await ProbeAsync(
            CreateHandler(),
            streaming: true);

        // Assert
        AssertMappedException(
            bufferedException,
            expectedExceptionType,
            expectedInnerExceptionType,
            statusCode);

        AssertMappedException(
            streamingException,
            expectedExceptionType,
            expectedInnerExceptionType,
            statusCode);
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
    [InlineData(
        HttpRequestError.Unknown,
        typeof(ProviderException))]
    public async Task TransportFailure_IsMappedToLlmException(
        HttpRequestError requestError,
        Type expectedExceptionType)
    {
        // Arrange
        HttpMessageHandler CreateHandler()
        {
            return new ScriptedOllamaHttpMessageHandler(
                (_, _) => Task.FromException<HttpResponseMessage>(
                    new HttpRequestException(
                        requestError,
                        "Simulated transport failure.")));
        }

        // Act
        var bufferedException = await ProbeAsync(
            CreateHandler(),
            streaming: false);

        var streamingException = await ProbeAsync(
            CreateHandler(),
            streaming: true);

        // Assert
        Assert.NotNull(bufferedException);
        Assert.NotNull(streamingException);

        Assert.Equal(
            expectedExceptionType,
            bufferedException.GetType());

        Assert.Equal(
            expectedExceptionType,
            streamingException.GetType());

        var bufferedInner = Assert.IsType<HttpRequestException>(
            bufferedException.InnerException);

        var streamingInner = Assert.IsType<HttpRequestException>(
            streamingException.InnerException);

        Assert.Equal(requestError, bufferedInner.HttpRequestError);
        Assert.Equal(requestError, streamingInner.HttpRequestError);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvalidJson_IsMappedToInvalidProviderResponseException(
        bool streaming)
    {
        // Arrange
        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "{invalid-json",
                        Encoding.UTF8,
                        "application/json")
                }));

        // Act
        var exception = await ProbeAsync(handler, streaming);

        // Assert
        var mappedException =
            Assert.IsType<InvalidProviderResponseException>(
                exception);

        Assert.IsAssignableFrom<JsonException>(
            mappedException.InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnexpectedException_IsNotMapped(
    bool streaming)
    {
        // Arrange
        var expectedException = new InvalidOperationException(
            "Unexpected application failure.");

        var handler = new ScriptedOllamaHttpMessageHandler(
            (_, _) => Task.FromException<HttpResponseMessage>(
                expectedException));

        // Act
        var exception = await ProbeAsync(handler, streaming);

        // Assert
        Assert.Same(expectedException, exception);
    }

    private static void AssertMappedException(
        Exception? exception,
        Type expectedExceptionType,
        Type expectedInnerExceptionType,
        HttpStatusCode statusCode)
    {
        Assert.NotNull(exception);

        Assert.Equal(
            expectedExceptionType,
            exception.GetType());

        Assert.NotNull(exception.InnerException);

        Assert.Equal(
            expectedInnerExceptionType,
            exception.InnerException.GetType());

        if (exception.InnerException is HttpRequestException httpException)
        {
            Assert.Equal(statusCode, httpException.StatusCode);
        }
    }

    private async Task<Exception?> ProbeAsync(
        HttpMessageHandler handler,
        bool streaming)
    {
        using var httpClient = new HttpClient(
            new OllamaErrorResponseHandler(handler))
        {
            BaseAddress = new Uri("http://127.0.0.1:11434"),

            Timeout = Timeout.InfiniteTimeSpan
        };

        using var chatClient = OllamaChatClientPipeline.Create(
            new OllamaApiClient(httpClient, "missing-model"),
            contextLength: 4096);

        var cancellationToken =
            TestContext.Current.CancellationToken;

        var exception = await Record.ExceptionAsync(async () =>
        {
            if (streaming)
            {
                await foreach (var update in chatClient
                    .GetStreamingResponseAsync(
                        "Hello",
                        cancellationToken: cancellationToken))
                {
                    _output.WriteLine(
                        $"Received update: {update.Text}");
                }
            }
            else
            {
                await chatClient.GetResponseAsync(
                    "Hello",
                    cancellationToken: cancellationToken);
            }
        });

        _output.WriteLine(
            $"Mode: {(streaming ? "Streaming" : "Buffered")}");

        if (exception is null)
        {
            _output.WriteLine("No exception.");
        }

        for (var current = exception;
             current is not null;
             current = current.InnerException)
        {
            _output.WriteLine(
                $"Exception: {current.GetType().FullName}");

            _output.WriteLine(
                $"Message: {current.Message}");

            if (current is HttpRequestException httpException)
            {
                _output.WriteLine(
                    $"StatusCode: {httpException.StatusCode}");

                _output.WriteLine(
                    $"HttpRequestError: {httpException.HttpRequestError}");
            }
        }

        return exception;
    }
}
