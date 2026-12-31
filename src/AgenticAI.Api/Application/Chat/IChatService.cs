namespace AgenticAI.Api.Application.Chat;

public interface IChatService
{
    Task<string> GetResponseAsync(
        string message,
        CancellationToken cancellationToken = default);
}
