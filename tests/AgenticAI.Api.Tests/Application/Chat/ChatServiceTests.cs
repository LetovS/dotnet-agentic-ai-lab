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

    [Fact]
    public async Task GetConversationResponseAsync_WhenCalled_ReturnsResponse()
    {
        // Arrange
        const string expectedResponse = "Your favorite language is C#.";

        var fakeChatClient = new FakeChatClient(expectedResponse);
        var service = new ChatService(fakeChatClient);

        var messages = CreateConversation();

        // Act
        var response = await service.GetConversationResponseAsync(
            messages,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expectedResponse, response);
    }

    [Fact]
    public async Task GetConversationResponseAsync_WhenCalled_ForwardsAllMessagesInOrder()
    {
        // Arrange
        var fakeChatClient = new FakeChatClient("Test response");
        var service = new ChatService(fakeChatClient);

        var messages = CreateConversation();

        // Act
        await service.GetConversationResponseAsync(
            messages,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(fakeChatClient.ReceivedMessages);

        Assert.Collection(
            fakeChatClient.ReceivedMessages,
            message =>
            {
                Assert.Equal(ChatRole.System, message.Role);
                Assert.Equal(messages[0].Content, message.Text);
            },
            message =>
            {
                Assert.Equal(ChatRole.User, message.Role);
                Assert.Equal(messages[1].Content, message.Text);
            },
            message =>
            {
                Assert.Equal(ChatRole.Assistant, message.Role);
                Assert.Equal(messages[2].Content, message.Text);
            },
            message =>
            {
                Assert.Equal(ChatRole.User, message.Role);
                Assert.Equal(messages[3].Content, message.Text);
            });

        Assert.Equal(1, fakeChatClient.GetResponseCallCount);
    }

    [Fact]
    public async Task GetConversationResponseAsync_WhenCalled_ForwardsCancellationToken()
    {
        // Arrange
        using var cancellationTokenSource =
            CancellationTokenSource.CreateLinkedTokenSource(
                TestContext.Current.CancellationToken);

        var fakeChatClient = new FakeChatClient("Test response");
        var service = new ChatService(fakeChatClient);

        var messages = CreateConversation();
        var cancellationToken = cancellationTokenSource.Token;

        // Act
        await service.GetConversationResponseAsync(
            messages,
            cancellationToken);

        // Assert
        Assert.Equal(
            cancellationToken,
            fakeChatClient.ReceivedCancellationToken);
    }

    [Fact]
    public async Task GetConversationResponseAsync_WhenRoleIsUnsupported_ThrowsException()
    {
        // Arrange
        var fakeChatClient = new FakeChatClient("Test response");
        var service = new ChatService(fakeChatClient);

        var messages = new[]
        {
        new ConversationMessage(
            ConversationRole.System,
            "You are a helpful assistant."),

        new ConversationMessage(
            (ConversationRole)999,
            "Unsupported message"),

        new ConversationMessage(
            ConversationRole.User,
            "Hello")
    };

        // Act
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => service.GetConversationResponseAsync(
                messages,
                TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(0, fakeChatClient.GetResponseCallCount);
    }

    private static IReadOnlyList<ConversationMessage> CreateConversation()
    {
        return
        [
            new ConversationMessage(
                ConversationRole.System,
                "You are a helpful assistant."),

            new ConversationMessage(
                ConversationRole.User,
                "My favorite language is C#."),

            new ConversationMessage(
                ConversationRole.Assistant,
                "C# is a great language."),

            new ConversationMessage(
                ConversationRole.User,
                "What is my favorite language?")
        ];
    }
}
