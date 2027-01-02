using System.Net;
using System.Text;
using System.Text.Json;

using AgenticAI.Api.Infrastructure.Ollama;
using AgenticAI.Api.Tests.Fakes;

using Microsoft.Extensions.AI;

using OllamaSharp;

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
    [InlineData(HttpStatusCode.BadRequest, "invalid request")]
    [InlineData(HttpStatusCode.NotFound, "model 'missing-model' not found")]
    [InlineData(HttpStatusCode.TooManyRequests, "too many requests")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "server is overloaded")]
    [InlineData(HttpStatusCode.InternalServerError, "internal server error")]
    public async Task HttpFailure_IsNotReportedAsSuccess(
        HttpStatusCode statusCode,
        string errorMessage)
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
        Assert.NotNull(bufferedException);
        Assert.NotNull(streamingException);
    }

    private async Task<Exception?> ProbeAsync(
        HttpMessageHandler handler,
        bool streaming)
    {
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://127.0.0.1:11434")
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
