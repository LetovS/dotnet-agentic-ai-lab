namespace AgenticAI.Api.Application.Chat;

public interface IChatService
{
    Task<string> GetResponseAsync(
        string message,
        CancellationToken cancellationToken = default);

    Task<string> GetResponseAsync(
        string message,
        GenerationOptions? options,
        CancellationToken cancellationToken = default);

    Task<string> GetConversationResponseAsync(
        IReadOnlyList<ConversationMessage> messages,
        CancellationToken cancellationToken = default);

    Task<string> GetConversationResponseAsync(
        IReadOnlyList<ConversationMessage> messages,
        GenerationOptions? options,
        CancellationToken cancellationToken = default);

    IAsyncEnumerable<string> GetStreamingResponseAsync(
        string message,
        GenerationOptions? options = null,
        CancellationToken cancellationToken = default);

    IAsyncEnumerable<string> GetConversationStreamingResponseAsync(
        IReadOnlyList<ConversationMessage> messages,
        GenerationOptions? options = null,
        CancellationToken cancellationToken = default);
}
