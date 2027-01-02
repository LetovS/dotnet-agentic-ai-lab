using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using AgenticAI.Api.Tests.Infrastructure;
using AgenticAI.Api.Tests.TestData.Reliability;

using Microsoft.Extensions.AI;

using Xunit;

namespace AgenticAI.Api.Tests.Integration;

public sealed class ChatErrorContractTests
{
    private const string TEST_RESPONSE = "Hello world!";

    private const string PROBLEM_CONTENT_TYPE =
        "application/problem+json";

    [Theory]
    [MemberData(
        nameof(ChatErrorCases.BeforeResponse),
        MemberType = typeof(ChatErrorCases))]
    public async Task PostChat_WhenProviderFailsBeforeResponse_ReturnsProblemDetails(
        string endpoint,
        string failureKind,
        int expectedStatus,
        string expectedCode,
        string expectedMessage)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;

        using var factory = new ChatApiFactory(TEST_RESPONSE);

        var exception =
            ChatErrorCases.CreateException(failureKind);

        factory.FakeChatClient.BufferedException = exception;

        factory.FakeChatClient.StreamingResponseFactory = _ =>
            FaultingStreamAsync(exception);

        using var client = factory.CreateClient();
        using var request = CreateRequest(endpoint);

        var streaming = endpoint.EndsWith(
            "/stream",
            StringComparison.Ordinal);

        // Act
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            token);

        // Assert
        await AssertProblemAsync(
            response,
            expectedStatus,
            expectedCode,
            expectedMessage,
            token);

        Assert.Equal(
            streaming ? 0 : 1,
            factory.FakeChatClient.GetResponseCallCount);

        Assert.Equal(
            streaming ? 1 : 0,
            factory.FakeChatClient.GetStreamingResponseCallCount);

        Assert.Equal(
            streaming ? 1 : 0,
            factory.FakeChatClient.StreamingDisposeCount);
    }

    [Theory]
    [InlineData("/api/chat", "")]
    [InlineData("/api/chat", " \t\r\n")]
    [InlineData("/api/chat/conversation", "")]
    [InlineData("/api/chat/conversation", " \t\r\n")]
    public async Task PostChat_WhenProviderReturnsNoText_ReturnsBadGateway(
        string endpoint,
        string responseText)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;

        using var factory = new ChatApiFactory(responseText);
        using var client = factory.CreateClient();
        using var request = CreateRequest(endpoint);

        // Act
        using var response = await client.SendAsync(
            request,
            token);

        // Assert
        await AssertProblemAsync(
            response,
            502,
            "invalid_provider_response",
            "LLM provider returned an invalid response.",
            token);

        Assert.Equal(
            1,
            factory.FakeChatClient.GetResponseCallCount);
    }

    [Theory]
    [InlineData("/api/chat")]
    [InlineData("/api/chat/conversation")]
    [InlineData("/api/chat/stream")]
    [InlineData("/api/chat/conversation/stream")]
    public async Task GetSwagger_WhenRequested_ContainsErrorContract(
        string endpoint)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;

        using var factory = new ChatApiFactory(TEST_RESPONSE);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(
            "/swagger/v1/swagger.json",
            token);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(token));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var responses = document.RootElement
            .GetProperty("paths")
            .GetProperty(endpoint)
            .GetProperty("post")
            .GetProperty("responses");

        foreach (var status in new[] { "500", "502", "503", "504" })
        {
            Assert.True(
                responses
                    .GetProperty(status)
                    .GetProperty("content")
                    .TryGetProperty(
                        PROBLEM_CONTENT_TYPE,
                        out _));
        }
    }

    private static HttpRequestMessage CreateRequest(
        string endpoint)
    {
        var conversation = endpoint.Contains(
            "/conversation",
            StringComparison.Ordinal);

        object payload = conversation
            ? new
            {
                messages = new[]
                {
                    new
                    {
                        role = "user",
                        content = "Hello"
                    }
                }
            }
            : new
            {
                message = "Hello"
            };

        var request = new HttpRequestMessage(
            HttpMethod.Post,
            endpoint)
        {
            Content = JsonContent.Create(payload)
        };

        request.Headers.Accept.ParseAdd(
            endpoint.EndsWith(
                "/stream",
                StringComparison.Ordinal)
                ? "text/event-stream"
                : "application/json");

        return request;
    }

    private static async IAsyncEnumerable<ChatResponseUpdate>
        FaultingStreamAsync(Exception exception)
    {
        yield return await
            Task.FromException<ChatResponseUpdate>(
                exception);
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        int expectedStatus,
        string expectedCode,
        string expectedMessage,
        CancellationToken cancellationToken)
    {
        Assert.Equal(
            expectedStatus,
            (int)response.StatusCode);

        Assert.Equal(
            PROBLEM_CONTENT_TYPE,
            response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content
            .ReadAsStringAsync(cancellationToken);

        using var document = JsonDocument.Parse(body);

        var problem = document.RootElement;

        Assert.Equal(
            expectedStatus,
            problem.GetProperty("status").GetInt32());

        Assert.Equal(
            expectedCode,
            problem.GetProperty("code").GetString());

        Assert.Equal(
            expectedMessage,
            problem.GetProperty("title").GetString());

        Assert.False(
            string.IsNullOrWhiteSpace(
                problem.GetProperty("traceId").GetString()));

        Assert.False(
            problem.TryGetProperty("stackTrace", out _));

        Assert.DoesNotContain(
            ChatErrorCases.PRIVATE_MESSAGE,
            body);
    }
}
