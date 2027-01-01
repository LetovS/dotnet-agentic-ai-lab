namespace AgenticAI.Api.Application.Chat;

public interface IChatService
{
    Task<string> GetResponseAsync(
        string message,
        CancellationToken cancellationToken = default);

    Task<string> GetConversationResponseAsync(
        IReadOnlyList<ConversationMessage> messages,
        CancellationToken cancellationToken = default);
}
