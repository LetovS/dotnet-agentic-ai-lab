using System.Text.Json;

using AgenticAI.Api.Infrastructure.Ollama;
using AgenticAI.Api.Tests.Fakes;

using Microsoft.Extensions.AI;

using OllamaSharp;

using Xunit;

namespace AgenticAI.Api.Tests.Infrastructure;

public sealed class OllamaRequestMappingTests
{
    [Fact]
    public async Task GetResponseAsync_WhenOptionsProvided_MapsOllamaRequest()
    {
        // Arrange
        var handler = new OllamaHttpMessageHandler();

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://127.0.0.1:11434")
        };

        using var chatClient = OllamaChatClientPipeline.Create(
            new OllamaApiClient(httpClient, "qwen2.5:3b"),
            contextLength: 8192);

        var options = new ChatOptions
        {
            Temperature = 0.0f,
            TopP = 0.9f,
            TopK = 40,
            MaxOutputTokens = 256,
            Seed = 0
        };

        // Act
        await chatClient.GetResponseAsync(
            "Hello",
            options,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("/api/chat", handler.RequestUri?.AbsolutePath);

        var request = handler.RequestBody;

        Assert.Equal(
            "qwen2.5:3b",
            request.GetProperty("model").GetString());

        var requestOptions = request.GetProperty("options");

        Assert.Equal(
            0.0f,
            requestOptions.GetProperty("temperature").GetSingle());

        Assert.Equal(
            0.9f,
            requestOptions.GetProperty("top_p").GetSingle());

        Assert.Equal(
            40,
            requestOptions.GetProperty("top_k").GetInt32());

        Assert.Equal(
            256,
            requestOptions.GetProperty("num_predict").GetInt32());

        Assert.Equal(
            0,
            requestOptions.GetProperty("seed").GetInt32());

        Assert.Equal(
            8192,
            requestOptions.GetProperty("num_ctx").GetInt32());
    }

    [Fact]
    public async Task GetResponseAsync_WhenOptionsOmitted_PreservesProviderDefaults()
    {
        // Arrange
        var handler = new OllamaHttpMessageHandler();

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://127.0.0.1:11434")
        };

        using var chatClient = OllamaChatClientPipeline.Create(
            new OllamaApiClient(httpClient, "qwen2.5:3b"),
            contextLength: 4096);

        // Act
        await chatClient.GetResponseAsync(
            "Hello",
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var options = handler.RequestBody.GetProperty("options");

        Assert.Equal(
            4096,
            options.GetProperty("num_ctx").GetInt32());

        AssertOptionIsUnset(options, "temperature");
        AssertOptionIsUnset(options, "top_p");
        AssertOptionIsUnset(options, "top_k");
        AssertOptionIsUnset(options, "num_predict");
        AssertOptionIsUnset(options, "seed");
    }

    private static void AssertOptionIsUnset(
        JsonElement options,
        string propertyName)
    {
        Assert.True(
            !options.TryGetProperty(propertyName, out var value) ||
            value.ValueKind == JsonValueKind.Null,
            $"Option '{propertyName}' must not be explicitly set.");
    }
}
