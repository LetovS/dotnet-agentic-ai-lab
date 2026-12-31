using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using AgenticAI.Api.Contracts.Chat;
using AgenticAI.Api.Tests.Infrastructure;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;

using Xunit;

namespace AgenticAI.Api.Tests.Integration;

public sealed class ChatApiIntegrationTests
{
    private const string TEST_MESSAGE = "What is an AI agent?";
    private const string TEST_RESPONSE = "An AI agent is an autonomous system.";

    [Fact]
    public async Task PostChat_WhenRequestIsValid_ReturnsOkWithResponse()
    {
        // Arrange
        using var factory = new ChatApiFactory(TEST_RESPONSE);
        using var client = factory.CreateClient();

        var request = new ChatRequestDto
        {
            Message = TEST_MESSAGE
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/chat", request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<ChatResponseDto>(TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(TEST_RESPONSE, result.Response);

        Assert.Equal(1, factory.FakeChatClient.GetResponseCallCount);

        var message = Assert.Single(factory.FakeChatClient.ReceivedMessages);

        Assert.Equal(ChatRole.User, message.Role);
        Assert.Equal(TEST_MESSAGE, message.Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public async Task PostChat_WhenMessageIsInvalid_ReturnsBadRequest(
        string? message)
    {
        // Arrange
        using var factory = new ChatApiFactory(TEST_RESPONSE);
        using var client = factory.CreateClient();

        var request = new ChatRequestDto
        {
            Message = message!
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/chat", request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await response.Content
            .ReadFromJsonAsync<ValidationProblemDetails>(TestContext.Current.CancellationToken);

        Assert.NotNull(problem);

        Assert.Contains(
            problem.Errors.Keys,
            key => string.Equals(
                key,
                nameof(ChatRequestDto.Message),
                StringComparison.OrdinalIgnoreCase));

        Assert.Equal(0, factory.FakeChatClient.GetResponseCallCount);
    }

    [Fact]
    public async Task GetSwagger_WhenRequested_ContainsChatEndpoint()
    {
        // Arrange
        using var factory = new ChatApiFactory(TEST_RESPONSE);
        using var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/swagger/v1/swagger.json", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken),
            cancellationToken: TestContext.Current.CancellationToken);

        var paths = document.RootElement.GetProperty("paths");

        Assert.True(paths.TryGetProperty("/api/chat", out var chatPath));
        Assert.True(chatPath.TryGetProperty("post", out _));
    }
}
