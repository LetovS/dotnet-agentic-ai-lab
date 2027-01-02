using AgenticAI.Api.Application.Chat;
using AgenticAI.Api.Application.Chat.Exceptions;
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
        var result = await chatService.GetResponseAsync(
            TEST_MESSAGE,
            expectedToken);

        // Assert
        Assert.Equal(TEST_RESPONSE, result);
        Assert.Equal(1, fakeChatClient.GetResponseCallCount);
        Assert.Null(fakeChatClient.ReceivedOptions);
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
        Assert.Equal(1, fakeChatClient.GetResponseCallCount);
        Assert.Null(fakeChatClient.ReceivedOptions);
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

    [Fact]
    public async Task GetResponseAsync_WhenOptionsProvided_ForwardsAllOptions()
    {
        // Arrange
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE);
        var service = new ChatService(fakeChatClient);

        var options = new GenerationOptions
        {
            Temperature = 0.3,
            TopP = 0.9,
            TopK = 40,
            MaxOutputTokens = 256,
            Seed = 42
        };

        // Act
        var response = await service.GetResponseAsync(
            TEST_MESSAGE,
            options,
            TestContext.Current.CancellationToken);

        // Assert
        var received = Assert.IsType<ChatOptions>(
            fakeChatClient.ReceivedOptions);

        Assert.Equal(0.3f, received.Temperature);
        Assert.Equal(0.9f, received.TopP);
        Assert.Equal(40, received.TopK);
        Assert.Equal(256, received.MaxOutputTokens);
        Assert.Equal(42L, received.Seed);

        Assert.Equal(TEST_RESPONSE, response);
        Assert.Equal(1, fakeChatClient.GetResponseCallCount);
    }

    [Fact]
    public async Task GetConversationResponseAsync_WhenOptionsProvided_ForwardsAllOptions()
    {
        // Arrange
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE);
        var service = new ChatService(fakeChatClient);

        var messages = CreateConversation();

        var options = new GenerationOptions
        {
            Temperature = 0.7,
            TopP = 0.8,
            TopK = 20,
            MaxOutputTokens = 512,
            Seed = 123
        };

        // Act
        var response = await service.GetConversationResponseAsync(
            messages,
            options,
            TestContext.Current.CancellationToken);

        // Assert
        var received = Assert.IsType<ChatOptions>(
            fakeChatClient.ReceivedOptions);

        Assert.Equal(0.7f, received.Temperature);
        Assert.Equal(0.8f, received.TopP);
        Assert.Equal(20, received.TopK);
        Assert.Equal(512, received.MaxOutputTokens);
        Assert.Equal(123L, received.Seed);

        Assert.Equal(messages.Count, fakeChatClient.ReceivedMessages.Count);
        Assert.Equal(TEST_RESPONSE, response);
        Assert.Equal(1, fakeChatClient.GetResponseCallCount);
    }

    [Fact]
    public async Task GetResponseAsync_WhenOptionsPartiallyProvided_PreservesZeroAndNullValues()
    {
        // Arrange
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE);
        var service = new ChatService(fakeChatClient);

        var options = new GenerationOptions
        {
            Temperature = 0,
            Seed = 0
        };

        // Act
        await service.GetResponseAsync(
            TEST_MESSAGE,
            options,
            TestContext.Current.CancellationToken);

        // Assert
        var received = Assert.IsType<ChatOptions>(
            fakeChatClient.ReceivedOptions);

        Assert.Equal(0.0f, received.Temperature);
        Assert.Equal(0L, received.Seed);

        Assert.Null(received.TopP);
        Assert.Null(received.TopK);
        Assert.Null(received.MaxOutputTokens);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetResponseAsync_WhenOptionsAreUnset_ForwardsNullOptions(
    bool useEmptyOptions)
    {
        // Arrange
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE);
        var service = new ChatService(fakeChatClient);

        GenerationOptions? options = useEmptyOptions
            ? new GenerationOptions()
            : null;

        // Act
        await service.GetResponseAsync(
            TEST_MESSAGE,
            options,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(fakeChatClient.ReceivedOptions);
        Assert.Equal(1, fakeChatClient.GetResponseCallCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetConversationResponseAsync_WhenOptionsAreUnset_ForwardsNullOptions(
        bool useEmptyOptions)
    {
        // Arrange
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE);
        var service = new ChatService(fakeChatClient);

        var messages = CreateConversation();

        GenerationOptions? options = useEmptyOptions
            ? new GenerationOptions()
            : null;

        // Act
        await service.GetConversationResponseAsync(
            messages,
            options,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(fakeChatClient.ReceivedOptions);
        Assert.Equal(1, fakeChatClient.GetResponseCallCount);
    }

    [Fact]
    public async Task GetResponseAsync_WhenCalledMultipleTimes_IsolatesOptionsBetweenRequests()
    {
        // Arrange
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE);
        var service = new ChatService(fakeChatClient);

        var firstOptions = new GenerationOptions
        {
            Temperature = 0,
            TopK = 40,
            MaxOutputTokens = 64,
            Seed = 42
        };

        var secondOptions = new GenerationOptions
        {
            Temperature = 1.2,
            MaxOutputTokens = 1024
        };

        var cancellationToken =
            TestContext.Current.CancellationToken;

        // Act
        await service.GetResponseAsync(
            TEST_MESSAGE,
            firstOptions,
            cancellationToken);

        var firstReceived = fakeChatClient.ReceivedOptions;

        await service.GetResponseAsync(
            TEST_MESSAGE,
            secondOptions,
            cancellationToken);

        var secondReceived = fakeChatClient.ReceivedOptions;

        await service.GetResponseAsync(
            TEST_MESSAGE,
            cancellationToken);

        var thirdReceived = fakeChatClient.ReceivedOptions;

        // Assert
        Assert.NotNull(firstReceived);
        Assert.NotNull(secondReceived);

        Assert.NotSame(firstReceived, secondReceived);

        Assert.Equal(0.0f, firstReceived.Temperature);
        Assert.Equal(40, firstReceived.TopK);
        Assert.Equal(64, firstReceived.MaxOutputTokens);
        Assert.Equal(42L, firstReceived.Seed);

        Assert.Equal(1.2f, secondReceived.Temperature);
        Assert.Equal(1024, secondReceived.MaxOutputTokens);
        Assert.Null(secondReceived.TopK);
        Assert.Null(secondReceived.Seed);

        Assert.Null(thirdReceived);

        Assert.Equal(3, fakeChatClient.GetResponseCallCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t\r\n")]
    public async Task GetResponseAsync_WhenResponseHasNoText_ThrowsInvalidProviderResponseException(
        string responseText)
    {
        // Arrange
        using var fakeChatClient =
            new FakeChatClient(responseText);

        var service = new ChatService(fakeChatClient);

        var cancellationToken =
            TestContext.Current.CancellationToken;

        // Act
        await Assert.ThrowsAsync<InvalidProviderResponseException>(
            () => service.GetResponseAsync(
                TEST_MESSAGE,
                cancellationToken));

        // Assert
        Assert.Equal(
            1,
            fakeChatClient.GetResponseCallCount);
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
