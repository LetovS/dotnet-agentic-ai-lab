using Microsoft.Extensions.AI;

namespace AgenticAI.Api.Tests.Fakes;

public sealed class FakeChatClient : IChatClient
{
    private readonly ChatResponse _response;

    public IReadOnlyList<ChatMessage> ReceivedMessages { get; private set; } = [];

    public ChatOptions? ReceivedOptions { get; private set; }

    public CancellationToken ReceivedCancellationToken { get; private set; }

    public int GetResponseCallCount { get; private set; }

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
        ReceivedMessages = chatMessages.ToArray();
        ReceivedOptions = options;
        ReceivedCancellationToken = cancellationToken;
        GetResponseCallCount++;

        return Task.FromResult(_response);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> chatMessages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException(
            "Streaming is not supported by this fake.");
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return null;
    }

    public void Dispose()
    {
    }
}
