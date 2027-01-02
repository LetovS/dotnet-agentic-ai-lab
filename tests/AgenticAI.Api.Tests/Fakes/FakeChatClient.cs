using System.Runtime.CompilerServices;

using Microsoft.Extensions.AI;

namespace AgenticAI.Api.Tests.Fakes;

public sealed class FakeChatClient : IChatClient
{
    private readonly ChatResponse _response;

    public IReadOnlyList<ChatMessage> ReceivedMessages { get; private set; } = [];

    public ChatOptions? ReceivedOptions { get; private set; }

    public CancellationToken ReceivedCancellationToken { get; private set; }

    public int GetResponseCallCount { get; private set; }

    public int GetStreamingResponseCallCount { get; private set; }

    public int StreamingDisposeCount { get; private set; }

    public Func<CancellationToken, IAsyncEnumerable<ChatResponseUpdate>>? StreamingResponseFactory { get; set; }

    public Exception? BufferedException { get; set; }

    public FakeChatClient(string responseText)
    {
        _response = new ChatResponse(
            new ChatMessage(ChatRole.Assistant, responseText));
    }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> chatMessages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ReceivedMessages = [.. chatMessages];
        ReceivedOptions = options;
        ReceivedCancellationToken = cancellationToken;
        GetResponseCallCount++;

        cancellationToken.ThrowIfCancellationRequested();

        if (BufferedException is not null)
        {
            return Task.FromException<ChatResponse>(
                BufferedException);
        }

        return Task.FromResult(_response);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> chatMessages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ReceivedMessages = chatMessages.ToArray();
        ReceivedOptions = options;
        ReceivedCancellationToken = cancellationToken;

        GetStreamingResponseCallCount++;

        return EnumerateStreamingResponseAsync(cancellationToken);
    }

    private async IAsyncEnumerable<ChatResponseUpdate> EnumerateStreamingResponseAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (StreamingResponseFactory is null)
            {
                yield return new ChatResponseUpdate(
                    ChatRole.Assistant,
                    _response.Text);

                yield break;
            }

            await foreach (var update in
                StreamingResponseFactory(cancellationToken)
                    .WithCancellation(cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                yield return update;
            }
        }
        finally
        {
            StreamingDisposeCount++;
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return null;
    }

    public void Dispose()
    {
    }
}
