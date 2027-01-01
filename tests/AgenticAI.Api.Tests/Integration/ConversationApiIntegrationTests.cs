using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using AgenticAI.Api.Contracts.Chat;
using AgenticAI.Api.Tests.Infrastructure;
using AgenticAI.Api.Tests.TestData.Chat;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;

using Xunit;

namespace AgenticAI.Api.Tests.Integration;

public sealed class ConversationApiIntegrationTests
{
    [Fact]
    public async Task Swagger_WhenRequested_ContainsConversationEndpoint()
    {
        // Arrange
        await using var factory = new ChatApiFactory("Test response");
        using var client = factory.CreateClient();

        var cancellationToken = TestContext.Current.CancellationToken;

        // Act
        using var response = await client.GetAsync(
            "/swagger/v1/swagger.json",
            cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var document = await response.Content.ReadFromJsonAsync<JsonElement>(
            cancellationToken: cancellationToken);

        var paths = document.GetProperty("paths");

        Assert.True(paths.TryGetProperty(
            "/api/chat/conversation",
            out var endpoint));

        Assert.True(endpoint.TryGetProperty("post", out var post));

        var responses = post.GetProperty("responses");

        Assert.True(responses.TryGetProperty("200", out _));
        Assert.True(responses.TryGetProperty("400", out _));
    }

    [Fact]
    public async Task PostConversation_WhenRequestIsValid_ReturnsResponse()
    {
        // Arrange
        const string expectedResponse = "Your favorite language is C#.";

        await using var factory = new ChatApiFactory(expectedResponse);
        using var client = factory.CreateClient();

        var cancellationToken = TestContext.Current.CancellationToken;

        var request = new
        {
            messages = new[]
            {
            new
            {
                role = "system",
                content = "You are a helpful assistant."
            },
            new
            {
                role = "user",
                content = "My favorite language is C#."
            },
            new
            {
                role = "assistant",
                content = "C# is a great language."
            },
            new
            {
                role = "user",
                content = "What is my favorite language?"
            }
        }
        };

        // Act
        using var response = await client.PostAsJsonAsync(
            "/api/chat/conversation",
            request,
            cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var responseDto = await response.Content
            .ReadFromJsonAsync<ChatResponseDto>(
                cancellationToken: cancellationToken);

        Assert.NotNull(responseDto);
        Assert.Equal(expectedResponse, responseDto.Response);

        Assert.Collection(
            factory.FakeChatClient.ReceivedMessages,
            message =>
            {
                Assert.Equal(ChatRole.System, message.Role);
                Assert.Equal(request.messages[0].content, message.Text);
            },
            message =>
            {
                Assert.Equal(ChatRole.User, message.Role);
                Assert.Equal(request.messages[1].content, message.Text);
            },
            message =>
            {
                Assert.Equal(ChatRole.Assistant, message.Role);
                Assert.Equal(request.messages[2].content, message.Text);
            },
            message =>
            {
                Assert.Equal(ChatRole.User, message.Role);
                Assert.Equal(request.messages[3].content, message.Text);
            });

        Assert.Equal(1, factory.FakeChatClient.GetResponseCallCount);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 4_000)]
    [InlineData(20, 400)]
    public async Task PostConversation_WhenHistoryWithinLimits_ReturnsOk(
        int messageCount,
        int messageLength)
    {
        // Arrange
        await using var factory = new ChatApiFactory("Test response");
        using var client = factory.CreateClient();

        var cancellationToken = TestContext.Current.CancellationToken;

        var content = new string('a', messageLength);

        var request = new
        {
            messages = Enumerable.Range(0, messageCount)
                .Select(_ => new
                {
                    role = "user",
                    content
                })
                .ToArray()
        };

        // Act
        using var response = await client.PostAsJsonAsync(
            "/api/chat/conversation",
            request,
            cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Assert.Equal(
            messageCount,
            factory.FakeChatClient.ReceivedMessages.Count);

        Assert.All(
            factory.FakeChatClient.ReceivedMessages,
            message =>
            {
                Assert.Equal(ChatRole.User, message.Role);
                Assert.Equal(content, message.Text);
            });

        Assert.Equal(1, factory.FakeChatClient.GetResponseCallCount);
    }

    [Theory]
    [ClassData(typeof(InvalidConversationRequestData))]
    public async Task PostConversation_WhenRequestIsInvalid_ReturnsBadRequest(
        string json,
        string expectedErrorKey)
    {
        // Arrange
        await using var factory = new ChatApiFactory("Test response");
        using var client = factory.CreateClient();

        var cancellationToken = TestContext.Current.CancellationToken;

        using var content = new StringContent(
            json,
            Encoding.UTF8,
            "application/json");

        // Act
        using var response = await client.PostAsync(
            "/api/chat/conversation",
            content,
            cancellationToken);

        // Assert
        await AssertValidationErrorAsync(
            response,
            factory,
            expectedErrorKey,
            cancellationToken);
    }

    [Theory]
    [InlineData(21, 1, "Messages")]
    [InlineData(1, 4_001, "Messages[0].Content")]
    [InlineData(3, 3_000, "Messages")]
    public async Task PostConversation_WhenHistoryExceedsLimits_ReturnsBadRequest(
        int messageCount,
        int messageLength,
        string expectedErrorKey)
    {
        // Arrange
        await using var factory = new ChatApiFactory("Test response");
        using var client = factory.CreateClient();

        var cancellationToken = TestContext.Current.CancellationToken;

        var content = new string('a', messageLength);

        var request = new
        {
            messages = Enumerable.Range(0, messageCount)
                .Select(_ => new
                {
                    role = "user",
                    content
                })
                .ToArray()
        };

        // Act
        using var response = await client.PostAsJsonAsync(
            "/api/chat/conversation",
            request,
            cancellationToken);

        // Assert
        await AssertValidationErrorAsync(
            response,
            factory,
            expectedErrorKey,
            cancellationToken);
    }

    private static async Task AssertValidationErrorAsync(
        HttpResponseMessage response,
        ChatApiFactory factory,
        string expectedErrorKey,
        CancellationToken cancellationToken)
    {
        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);

        var problemDetails = await response.Content
            .ReadFromJsonAsync<ValidationProblemDetails>(
                cancellationToken: cancellationToken);

        Assert.NotNull(problemDetails);
        Assert.Equal(400, problemDetails.Status);

        Assert.Contains(
            problemDetails.Errors.Keys,
            key => string.Equals(
                key,
                expectedErrorKey,
                StringComparison.OrdinalIgnoreCase));

        Assert.Equal(
            0,
            factory.FakeChatClient.GetResponseCallCount);
    }
}
