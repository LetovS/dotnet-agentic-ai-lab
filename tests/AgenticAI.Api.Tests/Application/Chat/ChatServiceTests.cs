using AgenticAI.Api.Application.Chat;
using AgenticAI.Api.Tests.Fakes;

using Microsoft.Extensions.AI;

using Xunit;

namespace AgenticAI.Api.Tests.Application.Chat;

public sealed class ChatServiceTests : IDisposable
{
    private const string TEST_MESSAGE = "What is an AI agent?";
    private const string TEST_RESPONSE = "An AI agent is an autonomous system.";

    private readonly CancellationTokenSource _cancellationTokenSource;

    public ChatServiceTests()
    {
        _cancellationTokenSource = new CancellationTokenSource();
    }

    public void Dispose()
    {
        _cancellationTokenSource.Dispose();
    }

    [Fact]
    public async Task GetResponseAsync_WhenChatClientReturnsResponse_ReturnsResponseText()
    {
        // Arrange
        var expectedToken = _cancellationTokenSource.Token;
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE);
        var chatService = new ChatService(fakeChatClient);

        // Act
        var result = await chatService.GetResponseAsync(TEST_MESSAGE, expectedToken);

        // Assert
        Assert.Equal(TEST_RESPONSE, result);
        Assert.Equal(1, fakeChatClient.GetResponseCallCount);
    }

    [Fact]
    public async Task GetResponseAsync_WhenCalled_SendsUserMessageToChatClient()
    {
        // Arrange
        var expectedToken = _cancellationTokenSource.Token;
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE);
        var chatService = new ChatService(fakeChatClient);

        // Act
        await chatService.GetResponseAsync(TEST_MESSAGE, expectedToken);

        // Assert
        var message = Assert.Single(fakeChatClient.ReceivedMessages);

        Assert.Equal(ChatRole.User, message.Role);
        Assert.Equal(TEST_MESSAGE, message.Text);
    }

    [Fact]
    public async Task GetResponseAsync_WhenCalled_ForwardsCancellationToken()
    {
        // Arrange
        var expectedToken = _cancellationTokenSource.Token;
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE);
        var chatService = new ChatService(fakeChatClient);

        // Act
        await chatService.GetResponseAsync(TEST_MESSAGE, expectedToken);

        // Assert
        Assert.Equal(
            expectedToken,
            fakeChatClient.ReceivedCancellationToken);
    }
}
