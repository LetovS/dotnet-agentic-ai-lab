using Microsoft.Extensions.AI;

namespace AgenticAI.Api.Application.Chat;

public sealed class ChatService : IChatService
{
    private readonly IChatClient _chatClient;

    public ChatService(IChatClient chatClient)
    {
        _chatClient = chatClient;
    }

    public async Task<string> GetResponseAsync(
        string message,
        CancellationToken cancellationToken = default)
    {
        var response = await _chatClient.GetResponseAsync(
            message,
            cancellationToken: cancellationToken);

        return response.Text;
    }
}
