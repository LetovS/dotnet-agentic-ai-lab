using Microsoft.Extensions.AI;

namespace AgenticAI.Api.Application.Chat;

public sealed class ChatService : IChatService
{
    private readonly IChatClient _chatClient;

    public ChatService(IChatClient chatClient)
    {
        _chatClient = chatClient;
    }

    public Task<string> GetResponseAsync(
        string message,
        CancellationToken cancellationToken = default)
    {
        var messages = new[]
        {
            new ConversationMessage(
                ConversationRole.User,
                message)
        };

        return GetConversationResponseAsync(
            messages,
            cancellationToken);
    }

    public async Task<string> GetConversationResponseAsync(
        IReadOnlyList<ConversationMessage> messages,
        CancellationToken cancellationToken = default)
    {
        var chatMessages = messages
            .Select(MapMessage)
            .ToArray();

        var response = await _chatClient.GetResponseAsync(
            chatMessages,
            cancellationToken: cancellationToken);

        return response.Text;
    }

    private static ChatMessage MapMessage(
        ConversationMessage message)
    {
        var role = message.Role switch
        {
            ConversationRole.System => ChatRole.System,
            ConversationRole.User => ChatRole.User,
            ConversationRole.Assistant => ChatRole.Assistant,

            _ => throw new ArgumentOutOfRangeException(
                nameof(message),
                message.Role,
                "Unsupported conversation role.")
        };

        return new ChatMessage(role, message.Content);
    }
}
