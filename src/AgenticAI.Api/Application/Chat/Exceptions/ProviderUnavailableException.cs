namespace AgenticAI.Api.Application.Chat.Exceptions;

public sealed class ProviderUnavailableException : LlmException
{
    public ProviderUnavailableException(Exception innerException)
        : base("LLM provider is unavailable.", innerException)
    {
    }
}
