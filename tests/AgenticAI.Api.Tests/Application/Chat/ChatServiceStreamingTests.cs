using System.Runtime.CompilerServices;

using AgenticAI.Api.Application.Chat;
using AgenticAI.Api.Application.Chat.Exceptions;
using AgenticAI.Api.Tests.Fakes;

using Microsoft.Extensions.AI;

using Xunit;

namespace AgenticAI.Api.Tests.Application.Chat;

public sealed class ChatServiceStreamingTests
{
    private const string TEST_MESSAGE = "What is RAG?";
    private const string TEST_RESPONSE = "Hello world!";

    [Fact]
    public async Task GetStreamingResponseAsync_WhenEnumerated_ReturnsNonEmptyChunksInOrder()
    {
        // Arrange
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE)
        {
            StreamingResponseFactory = _ => CreateUpdatesAsync(
                new ChatResponseUpdate(),
                new ChatResponseUpdate(ChatRole.Assistant, "Hello"),
                new ChatResponseUpdate(ChatRole.Assistant, ""),
                new ChatResponseUpdate(ChatRole.Assistant, " "),
                new ChatResponseUpdate(ChatRole.Assistant, "world"),
                new ChatResponseUpdate(ChatRole.Assistant, "\n"),
                new ChatResponseUpdate(ChatRole.Assistant, "!"))
        };

        var service = new ChatService(fakeChatClient);
        var token = TestContext.Current.CancellationToken;

        // Act
        var result = await ReadAllAsync(
            service.GetStreamingResponseAsync(
                TEST_MESSAGE,
                cancellationToken: token),
            token);

        // Assert
        Assert.Equal(
            new[] { "Hello", " ", "world", "\n", "!" },
            result);

        var message = Assert.Single(fakeChatClient.ReceivedMessages);

        Assert.Equal(ChatRole.User, message.Role);
        Assert.Equal(TEST_MESSAGE, message.Text);

        Assert.Equal(1, fakeChatClient.GetStreamingResponseCallCount);
        Assert.Equal(0, fakeChatClient.GetResponseCallCount);
        Assert.Equal(1, fakeChatClient.StreamingDisposeCount);
    }

    [Fact]
    public async Task GetConversationStreamingResponseAsync_WhenCalled_ForwardsMessagesAndOptions()
    {
        // Arrange
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE);
        var service = new ChatService(fakeChatClient);
        var token = TestContext.Current.CancellationToken;

        var messages = new[]
        {
            new ConversationMessage(
                ConversationRole.System, "Answer in English."),

            new ConversationMessage(
                ConversationRole.User, "What is RAG?"),

            new ConversationMessage(
                ConversationRole.Assistant, "Retrieval-Augmented Generation."),

            new ConversationMessage(
                ConversationRole.User, "Explain its advantages.")
        };

        var options = new GenerationOptions
        {
            Temperature = 0.3,
            TopP = 0.9,
            TopK = 40,
            MaxOutputTokens = 256,
            Seed = 42
        };

        // Act
        var result = await ReadAllAsync(
            service.GetConversationStreamingResponseAsync(
                messages,
                options,
                token),
            token);

        // Assert
        Assert.Equal(TEST_RESPONSE, Assert.Single(result));

        Assert.Equal(
            new[]
            {
                ChatRole.System,
                ChatRole.User,
                ChatRole.Assistant,
                ChatRole.User
            },
            fakeChatClient.ReceivedMessages
                .Select(message => message.Role)
                .ToArray());

        Assert.Equal(
            messages.Select(message => message.Content).ToArray(),
            fakeChatClient.ReceivedMessages
                .Select(message => message.Text)
                .ToArray());

        var receivedOptions = fakeChatClient.ReceivedOptions;

        Assert.NotNull(receivedOptions);

        Assert.Equal(0.3f, receivedOptions.Temperature);
        Assert.Equal(0.9f, receivedOptions.TopP);
        Assert.Equal(40, receivedOptions.TopK);
        Assert.Equal(256, receivedOptions.MaxOutputTokens);
        Assert.Equal(42L, receivedOptions.Seed);

        Assert.Equal(token, fakeChatClient.ReceivedCancellationToken);
        Assert.Equal(1, fakeChatClient.GetStreamingResponseCallCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetStreamingResponseAsync_WhenOptionsAreEmpty_ForwardsNull(
        bool createEmptyOptions)
    {
        // Arrange
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE);
        var service = new ChatService(fakeChatClient);
        var token = TestContext.Current.CancellationToken;

        var options = createEmptyOptions
            ? new GenerationOptions()
            : null;

        // Act
        await ReadAllAsync(
            service.GetStreamingResponseAsync(
                TEST_MESSAGE,
                options,
                token),
            token);

        // Assert
        Assert.Null(fakeChatClient.ReceivedOptions);
        Assert.Equal(1, fakeChatClient.GetStreamingResponseCallCount);
    }    

    [Fact]
    public async Task GetStreamingResponseAsync_WhenProviderReturnsNoUpdates_ThrowsInvalidProviderResponseException()
    {
        // Arrange
        using var fakeChatClient = new FakeChatClient(TEST_RESPONSE)
        {
            StreamingResponseFactory = _ => CreateUpdatesAsync()
        };

        var service = new ChatService(fakeChatClient);
        var token = TestContext.Current.CancellationToken;

        // Act
        await Assert.ThrowsAsync<InvalidProviderResponseException>(
            () => ReadAllAsync(
                service.GetStreamingResponseAsync(
                    TEST_MESSAGE,
                    cancellationToken: token),
                token));

        // Assert
        Assert.Equal(1, fakeChatClient.StreamingDisposeCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \r\n\t")]
    public async Task GetStreamingResponseAsync_WhenUpdatesHaveNoText_ThrowsInvalidProviderResponseException(
        string text)
    {
        // Arrange
        using var fakeChatClient = new FakeChatClient(TEST_RESPONSE)
        {
            StreamingResponseFactory = _ => CreateUpdatesAsync(
                new ChatResponseUpdate(),
                new ChatResponseUpdate(ChatRole.Assistant, text),
                new ChatResponseUpdate())
        };

        var service = new ChatService(fakeChatClient);
        var token = TestContext.Current.CancellationToken;

        // Act
        await Assert.ThrowsAsync<InvalidProviderResponseException>(
            () => ReadAllAsync(
                service.GetStreamingResponseAsync(
                    TEST_MESSAGE,
                    cancellationToken: token),
                token));

        // Assert
        Assert.Equal(1, fakeChatClient.StreamingDisposeCount);
    }

    [Fact]
    public async Task GetStreamingResponseAsync_WhenEnumerated_DeliversFirstChunkBeforeCompletion()
    {
        // Arrange
        using var source =
            CancellationTokenSource.CreateLinkedTokenSource(
                TestContext.Current.CancellationToken);

        source.CancelAfter(TimeSpan.FromSeconds(10));

        var release = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var fakeChatClient = new FakeChatClient(TEST_RESPONSE)
        {
            StreamingResponseFactory = token =>
                StreamWithGateAsync(release.Task, token)
        };

        var service = new ChatService(fakeChatClient);

        var stream = service.GetStreamingResponseAsync(
            TEST_MESSAGE,
            cancellationToken: source.Token);

        // Assert lazy execution
        Assert.Equal(0, fakeChatClient.GetStreamingResponseCallCount);

        // Act / Assert
        await using var enumerator = stream.GetAsyncEnumerator();

        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal("Hello", enumerator.Current);
        Assert.Equal(1, fakeChatClient.GetStreamingResponseCallCount);

        var pending = enumerator.MoveNextAsync().AsTask();

        var wasWaiting = !pending.IsCompleted;

        release.SetResult(true);

        Assert.True(await pending);
        Assert.True(wasWaiting);
        Assert.Equal(" world!", enumerator.Current);

        Assert.False(await enumerator.MoveNextAsync());
        Assert.Equal(1, fakeChatClient.StreamingDisposeCount);
    }

    [Fact]
    public async Task GetStreamingResponseAsync_WhenConsumerStops_DisposesProviderStream()
    {
        // Arrange
        var fakeChatClient = new FakeChatClient(TEST_RESPONSE)
        {
            StreamingResponseFactory = _ => CreateUpdatesAsync(
                new ChatResponseUpdate(ChatRole.Assistant, "Hello"),
                new ChatResponseUpdate(ChatRole.Assistant, " world!"))
        };

        var service = new ChatService(fakeChatClient);
        var token = TestContext.Current.CancellationToken;

        // Act
        await foreach (var text in service.GetStreamingResponseAsync(
            TEST_MESSAGE,
            cancellationToken: token))
        {
            break;
        }

        // Assert
        Assert.Equal(1, fakeChatClient.GetStreamingResponseCallCount);
        Assert.Equal(1, fakeChatClient.StreamingDisposeCount);
    }

    [Fact]
    public async Task GetStreamingResponseAsync_WhenAlreadyCancelled_DoesNotCallProvider()
    {
        // Arrange
        using var source =
            CancellationTokenSource.CreateLinkedTokenSource(
                TestContext.Current.CancellationToken);

        source.Cancel();

        var fakeChatClient = new FakeChatClient(TEST_RESPONSE);
        var service = new ChatService(fakeChatClient);

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ReadAllAsync(
                service.GetStreamingResponseAsync(
                    TEST_MESSAGE,
                    cancellationToken: source.Token),
                source.Token));

        // Assert
        Assert.Equal(0, fakeChatClient.GetStreamingResponseCallCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetStreamingResponseAsync_WhenCancelledDuringEnumeration_DisposesProviderStream(
        bool useEnumeratorCancellation)
    {
        // Arrange
        using var source =
            CancellationTokenSource.CreateLinkedTokenSource(
                TestContext.Current.CancellationToken);

        var release = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var fakeChatClient = new FakeChatClient(TEST_RESPONSE)
        {
            StreamingResponseFactory = token =>
                StreamWithGateAsync(release.Task, token)
        };

        var service = new ChatService(fakeChatClient);

        var stream = service.GetStreamingResponseAsync(
            TEST_MESSAGE,
            cancellationToken: useEnumeratorCancellation
                ? CancellationToken.None
                : source.Token);

        await using var enumerator = stream.GetAsyncEnumerator(
            useEnumeratorCancellation
                ? source.Token
                : CancellationToken.None);

        Assert.True(await enumerator.MoveNextAsync());

        // Act
        var pending = enumerator.MoveNextAsync().AsTask();

        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => pending);

        // Assert
        Assert.Equal(
            source.Token,
            fakeChatClient.ReceivedCancellationToken);

        Assert.Equal(1, fakeChatClient.StreamingDisposeCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetStreamingResponseAsync_WhenProviderFails_PropagatesException(
        bool yieldFirst)
    {
        // Arrange
        var exception = new InvalidOperationException(
            "Simulated provider failure.");

        var fakeChatClient = new FakeChatClient(TEST_RESPONSE)
        {
            StreamingResponseFactory = _ =>
                FaultingStreamAsync(yieldFirst, exception)
        };

        var service = new ChatService(fakeChatClient);
        var token = TestContext.Current.CancellationToken;

        await using var enumerator = service
            .GetStreamingResponseAsync(
                TEST_MESSAGE,
                cancellationToken: token)
            .GetAsyncEnumerator();

        if (yieldFirst)
        {
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal("Hello", enumerator.Current);
        }

        // Act
        var actual = await Assert.ThrowsAsync<InvalidOperationException>(
            async () =>
            {
                await enumerator.MoveNextAsync();
            });

        // Assert
        Assert.Same(exception, actual);
        Assert.Equal(1, fakeChatClient.StreamingDisposeCount);
    }

    private static async Task<List<string>> ReadAllAsync(
        IAsyncEnumerable<string> stream,
        CancellationToken cancellationToken)
    {
        var result = new List<string>();

        await foreach (var text in stream
            .WithCancellation(cancellationToken))
        {
            result.Add(text);
        }

        return result;
    }

    private static async IAsyncEnumerable<ChatResponseUpdate>
        CreateUpdatesAsync(params ChatResponseUpdate[] updates)
    {
        await Task.Yield();

        foreach (var update in updates)
        {
            yield return update;
        }
    }

    private static async IAsyncEnumerable<ChatResponseUpdate>
        StreamWithGateAsync(
            Task release,
            [EnumeratorCancellation]
            CancellationToken cancellationToken)
    {
        yield return new ChatResponseUpdate(
            ChatRole.Assistant,
            "Hello");

        await release.WaitAsync(cancellationToken);

        yield return new ChatResponseUpdate(
            ChatRole.Assistant,
            " world!");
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
}
