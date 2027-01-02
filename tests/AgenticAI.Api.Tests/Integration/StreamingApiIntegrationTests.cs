using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

using AgenticAI.Api.Tests.Infrastructure;
using AgenticAI.Api.Tests.TestData.Reliability;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;

using Xunit;

namespace AgenticAI.Api.Tests.Integration;

public sealed class StreamingApiIntegrationTests
{
    private const string CHAT_STREAM = "/api/chat/stream";

    private const string CONVERSATION_STREAM =
        "/api/chat/conversation/stream";

    private const string SSE_CONTENT_TYPE = "text/event-stream";
    private const string TEST_RESPONSE = "Hello world!";

    [Theory]
    [InlineData(CHAT_STREAM)]
    [InlineData(CONVERSATION_STREAM)]
    public async Task PostStream_WhenRequestIsValid_ReturnsOrderedSseEvents(
        string endpoint)
    {
        // Arrange
        using var source = CreateTestTimeout();
        using var factory = new ChatApiFactory(TEST_RESPONSE);

        factory.FakeChatClient.StreamingResponseFactory = _ =>
            CreateUpdatesAsync("Hello", "", " ", "мир", "\n", "!");

        using var client = factory.CreateClient();
        using var request = CreateValidRequest(endpoint);

        // Act
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            source.Token);

        var events = await ReadAllEventsAsync(
            response,
            source.Token);

        // Assert
        AssertSseResponse(response);

        Assert.Equal(
            new[] { "delta", "delta", "delta", "delta", "delta", "completed" },
            events.Select(item => item.Name).ToArray());

        Assert.Equal(
            new[] { "Hello", " ", "мир", "\n", "!" },
            events
                .Where(item => item.Name == "delta")
                .Select(item => item.Data.GetProperty("text").GetString())
                .ToArray());

        Assert.Equal(
            JsonValueKind.Object,
            events[^1].Data.ValueKind);

        Assert.Empty(events[^1].Data.EnumerateObject());

        var fake = factory.FakeChatClient;

        Assert.Equal(1, fake.GetStreamingResponseCallCount);
        Assert.Equal(0, fake.GetResponseCallCount);
        Assert.Equal(1, fake.StreamingDisposeCount);

        var expectedRoles = endpoint == CHAT_STREAM
            ? new[] { ChatRole.User }
            : new[]
            {
                ChatRole.System,
                ChatRole.User,
                ChatRole.Assistant,
                ChatRole.User
            };

        var expectedMessages = endpoint == CHAT_STREAM
            ? new[] { "Explain RAG." }
            : new[]
            {
                "Answer in English.",
                "What is RAG?",
                "Retrieval-Augmented Generation.",
                "Explain RAG."
            };

        Assert.Equal(
            expectedRoles,
            fake.ReceivedMessages.Select(item => item.Role).ToArray());

        Assert.Equal(
            expectedMessages,
            fake.ReceivedMessages.Select(item => item.Text).ToArray());

        var options = fake.ReceivedOptions;

        Assert.NotNull(options);

        Assert.Equal(0f, options.Temperature);
        Assert.Equal(0.9f, options.TopP);
        Assert.Equal(40, options.TopK);
        Assert.Equal(256, options.MaxOutputTokens);
        Assert.Equal(42L, options.Seed);
    }

    [Theory]
    [InlineData(CHAT_STREAM)]
    [InlineData(CONVERSATION_STREAM)]
    public async Task PostStream_WhenProviderReturnsNoText_ReturnsBadGateway(
        string endpoint)
    {
        // Arrange
        using var source = CreateTestTimeout();
        using var factory = new ChatApiFactory(TEST_RESPONSE);

        factory.FakeChatClient.StreamingResponseFactory = _ =>
            CreateUpdatesAsync();

        using var client = factory.CreateClient();
        using var request = CreateValidRequest(endpoint);

        // Act
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            source.Token);

        // Assert
        Assert.Equal(
            HttpStatusCode.BadGateway,
            response.StatusCode);

        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(
                source.Token));

        Assert.Equal(
            "invalid_provider_response",
            document.RootElement
                .GetProperty("code")
                .GetString());

        Assert.Equal(
            1,
            factory.FakeChatClient.StreamingDisposeCount);
    }

    [Theory]
    [InlineData(CHAT_STREAM)]
    [InlineData(CONVERSATION_STREAM)]
    public async Task PostStream_WhenProviderReturnsOnlyWhitespace_ReturnsSseError(
        string endpoint)
    {
        // Arrange
        using var source = CreateTestTimeout();

        using var factory = new ChatApiFactory(TEST_RESPONSE);

        factory.FakeChatClient.StreamingResponseFactory = _ =>
            CreateUpdatesAsync(" ", "\t");

        using var client = factory.CreateClient();
        using var request = CreateValidRequest(endpoint);

        // Act
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            source.Token);

        var events = await ReadAllEventsAsync(
            response,
            source.Token);

        // Assert
        AssertSseResponse(response);

        Assert.Equal(
            new[] { "delta", "delta", "error" },
            events.Select(item => item.Name).ToArray());

        Assert.Equal(
            "invalid_provider_response",
            events[^1].Data.GetProperty("code").GetString());

        Assert.Equal(
            1,
            factory.FakeChatClient.StreamingDisposeCount);
    }

    [Theory]
    [InlineData(CHAT_STREAM, """{"message":" "}""")]
    [InlineData(CHAT_STREAM, "{\"message\":")]
    [InlineData(CHAT_STREAM, """{"message":"Hello","options":{"temperature":3}}""")]
    [InlineData(CONVERSATION_STREAM, """{"messages":[]}""")]
    [InlineData(CONVERSATION_STREAM, """{"messages":[{"role":"user","content":"Hello"}],"options":{"topK":0}}""")]
    public async Task PostStream_WhenRequestIsInvalid_ReturnsBadRequest(
        string endpoint,
        string json)
    {
        // Arrange
        using var source = CreateTestTimeout();
        using var factory = new ChatApiFactory(TEST_RESPONSE);
        using var client = factory.CreateClient();
        using var request = CreateRequest(endpoint, json);

        // Act
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            source.Token);

        // Assert
        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);

        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content
            .ReadFromJsonAsync<ValidationProblemDetails>(
                source.Token);

        Assert.NotNull(problem);
        Assert.NotEmpty(problem.Errors);

        Assert.Equal(
            0,
            factory.FakeChatClient.GetStreamingResponseCallCount);
    }

    [Theory]
    [MemberData(
    nameof(ChatErrorCases.AfterResponse),
    MemberType = typeof(ChatErrorCases))]
    public async Task PostStream_WhenProviderFailsAfterDelta_ReturnsTypedSseError(
        string endpoint,
        string failureKind,
        string expectedCode,
        string expectedMessage)
    {
        // Arrange
        using var source = CreateTestTimeout();

        using var factory = new ChatApiFactory(TEST_RESPONSE);

        var exception =
            ChatErrorCases.CreateException(failureKind);

        factory.FakeChatClient.StreamingResponseFactory = _ =>
            FaultingStreamAsync(
                yieldFirst: true,
                exception);

        using var client = factory.CreateClient();
        using var request = CreateValidRequest(endpoint);

        // Act
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            source.Token);

        var events = await ReadAllEventsAsync(
            response,
            source.Token);

        // Assert
        AssertSseResponse(response);

        Assert.Equal(
            new[] { "delta", "error" },
            events.Select(item => item.Name).ToArray());

        Assert.Equal(
            "Hello",
            events[0].Data.GetProperty("text").GetString());

        var error = events[1].Data;

        Assert.Equal(
            expectedCode,
            error.GetProperty("code").GetString());

        Assert.Equal(
            expectedMessage,
            error.GetProperty("message").GetString());

        Assert.False(
            string.IsNullOrWhiteSpace(
                error.GetProperty("traceId").GetString()));

        Assert.False(
            error.TryGetProperty("stackTrace", out _));

        Assert.DoesNotContain(
            ChatErrorCases.PRIVATE_MESSAGE,
            error.GetRawText());

        Assert.Equal(
            1,
            factory.FakeChatClient.GetStreamingResponseCallCount);

        Assert.Equal(
            1,
            factory.FakeChatClient.StreamingDisposeCount);
    }

    [Theory]
    [InlineData(CHAT_STREAM)]
    [InlineData(CONVERSATION_STREAM)]
    public async Task PostStream_WhenProviderIsWaiting_DeliversFirstEvent(
        string endpoint)
    {
        // Arrange
        using var source = CreateTestTimeout();

        var release = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        using var factory = new ChatApiFactory(TEST_RESPONSE);

        factory.FakeChatClient.StreamingResponseFactory = token =>
            GatedStreamAsync(release.Task, null, token);

        using var client = factory.CreateClient();
        using var request = CreateValidRequest(endpoint);

        try
        {
            // Act
            using var response = await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                source.Token);

            using var reader = new StreamReader(
                await response.Content.ReadAsStreamAsync(source.Token),
                leaveOpen: true);

            var first = await ReadRequiredEventAsync(
                reader,
                source.Token);

            // Assert
            AssertSseResponse(response);

            Assert.Equal("delta", first.Name);

            Assert.Equal(
                "Hello",
                first.Data.GetProperty("text").GetString());

            Assert.False(release.Task.IsCompleted);

            Assert.Equal(
                0,
                factory.FakeChatClient.StreamingDisposeCount);

            // Continue generation
            release.SetResult(true);

            var second = await ReadRequiredEventAsync(
                reader,
                source.Token);

            Assert.Equal("delta", second.Name);

            Assert.Equal(
                " world!",
                second.Data.GetProperty("text").GetString());

            var completed = await ReadRequiredEventAsync(
                reader,
                source.Token);

            Assert.Equal("completed", completed.Name);

            Assert.Null(
                await ReadEventAsync(reader, source.Token));
        }
        finally
        {
            release.TrySetResult(true);
        }
    }

    [Theory]
    [InlineData(CHAT_STREAM)]
    [InlineData(CONVERSATION_STREAM)]
    public async Task PostStream_WhenClientDisconnects_CancelsProvider(
        string endpoint)
    {
        // Arrange
        using var source = CreateTestTimeout();

        var release = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var stopped = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        using var factory = new ChatApiFactory(TEST_RESPONSE);

        factory.FakeChatClient.StreamingResponseFactory = token =>
            GatedStreamAsync(release.Task, stopped, token);

        using var client = factory.CreateClient();
        using var request = CreateValidRequest(endpoint);

        try
        {
            using var response = await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                source.Token);

            using var reader = new StreamReader(
                await response.Content.ReadAsStreamAsync(source.Token),
                leaveOpen: true);

            var first = await ReadRequiredEventAsync(
                reader,
                source.Token);

            Assert.Equal("delta", first.Name);
            Assert.False(stopped.Task.IsCompleted);

            // Act
            response.Dispose();

            var providerCancelled = await stopped.Task
                .WaitAsync(source.Token);

            // Assert
            Assert.True(providerCancelled);

            Assert.True(
                factory.FakeChatClient
                    .ReceivedCancellationToken
                    .IsCancellationRequested);

            Assert.False(release.Task.IsCompleted);
        }
        finally
        {
            release.TrySetResult(true);
        }
    }

    [Theory]
    [InlineData(CHAT_STREAM)]
    [InlineData(CONVERSATION_STREAM)]
    public async Task GetSwagger_WhenRequested_ContainsStreamingContract(
        string endpoint)
    {
        // Arrange
        using var source = CreateTestTimeout();
        using var factory = new ChatApiFactory(TEST_RESPONSE);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(
            "/swagger/v1/swagger.json",
            source.Token);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(source.Token));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var responses = document.RootElement
            .GetProperty("paths")
            .GetProperty(endpoint)
            .GetProperty("post")
            .GetProperty("responses");

        Assert.True(
            responses
                .GetProperty("200")
                .GetProperty("content")
                .TryGetProperty(SSE_CONTENT_TYPE, out _));

        Assert.True(
            responses
                .GetProperty("400")
                .GetProperty("content")
                .TryGetProperty("application/problem+json", out _));
    }

    private static CancellationTokenSource CreateTestTimeout()
    {
        var source =
            CancellationTokenSource.CreateLinkedTokenSource(
                TestContext.Current.CancellationToken);

        source.CancelAfter(TimeSpan.FromSeconds(30));

        return source;
    }

    private static HttpRequestMessage CreateValidRequest(
        string endpoint)
    {
        var json = endpoint == CHAT_STREAM
            ? """
              {
                  "message": "Explain RAG.",
                  "options": {
                      "temperature": 0,
                      "topP": 0.9,
                      "topK": 40,
                      "maxOutputTokens": 256,
                      "seed": 42
                  }
              }
              """
            : """
              {
                  "messages": [
                      {"role":"system","content":"Answer in English."},
                      {"role":"user","content":"What is RAG?"},
                      {"role":"assistant","content":"Retrieval-Augmented Generation."},
                      {"role":"user","content":"Explain RAG."}
                  ],
                  "options": {
                      "temperature": 0,
                      "topP": 0.9,
                      "topK": 40,
                      "maxOutputTokens": 256,
                      "seed": 42
                  }
              }
              """;

        return CreateRequest(endpoint, json);
    }

    private static HttpRequestMessage CreateRequest(
        string endpoint,
        string json)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            endpoint)
        {
            Content = new StringContent(
                json,
                Encoding.UTF8,
                "application/json")
        };

        request.Headers.Accept.ParseAdd(SSE_CONTENT_TYPE);

        return request;
    }

    private static void AssertSseResponse(
        HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Equal(
            SSE_CONTENT_TYPE,
            response.Content.Headers.ContentType?.MediaType);

        Assert.Equal(
            "utf-8",
            response.Content.Headers.ContentType?.CharSet);

        var cacheControl = response.Headers.CacheControl;

        Assert.NotNull(cacheControl);
        Assert.True(cacheControl.NoCache);
        Assert.True(cacheControl.NoStore);
    }

    private static async Task<List<(string Name, JsonElement Data)>>
        ReadAllEventsAsync(
            HttpResponseMessage response,
            CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            leaveOpen: true);

        var result = new List<(string Name, JsonElement Data)>();

        while (await ReadEventAsync(
            reader,
            cancellationToken) is { } item)
        {
            result.Add(item);
        }

        return result;
    }

    private static async Task<(string Name, JsonElement Data)>
        ReadRequiredEventAsync(
            StreamReader reader,
            CancellationToken cancellationToken)
    {
        return await ReadEventAsync(reader, cancellationToken)
            ?? throw new InvalidDataException(
                "Expected SSE event, but stream ended.");
    }

    private static async Task<(string Name, JsonElement Data)?>
        ReadEventAsync(
            StreamReader reader,
            CancellationToken cancellationToken)
    {
        const string EVENT_PREFIX = "event: ";
        const string DATA_PREFIX = "data: ";

        var eventLine = await reader.ReadLineAsync(
            cancellationToken);

        if (eventLine is null)
        {
            return null;
        }

        Assert.StartsWith(EVENT_PREFIX, eventLine);

        var dataLine = await reader.ReadLineAsync(
            cancellationToken);

        Assert.NotNull(dataLine);
        Assert.StartsWith(DATA_PREFIX, dataLine);

        var separator = await reader.ReadLineAsync(
            cancellationToken);

        Assert.Equal(string.Empty, separator);

        using var document = JsonDocument.Parse(
            dataLine[DATA_PREFIX.Length..]);

        return (
            eventLine[EVENT_PREFIX.Length..],
            document.RootElement.Clone());
    }

    private static async IAsyncEnumerable<ChatResponseUpdate>
        CreateUpdatesAsync(params string[] chunks)
    {
        await Task.Yield();

        foreach (var chunk in chunks)
        {
            yield return new ChatResponseUpdate(
                ChatRole.Assistant,
                chunk);
        }
    }

    private static async IAsyncEnumerable<ChatResponseUpdate>
        FaultingStreamAsync(
            bool yieldFirst,
            Exception exception)
    {
        await Task.Yield();

        if (yieldFirst)
        {
            yield return new ChatResponseUpdate(
                ChatRole.Assistant,
                "Hello");
        }

        throw exception;
    }

    private static async IAsyncEnumerable<ChatResponseUpdate>
        GatedStreamAsync(
            Task release,
            TaskCompletionSource<bool>? stopped,
            [EnumeratorCancellation]
            CancellationToken cancellationToken)
    {
        try
        {
            yield return new ChatResponseUpdate(
                ChatRole.Assistant,
                "Hello");

            await release.WaitAsync(cancellationToken);

            yield return new ChatResponseUpdate(
                ChatRole.Assistant,
                " world!");
        }
        finally
        {
            stopped?.TrySetResult(
                cancellationToken.IsCancellationRequested);
        }
    }
}
