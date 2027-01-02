namespace AgenticAI.Api.Application.Chat.Exceptions;

public sealed class ProviderTimeoutException : LlmException
{
    public ProviderTimeoutException(Exception innerException)
        : base("LLM generation timed out.", innerException)
    {
    }
}
