namespace AgenticAI.Api.Application.Chat.Exceptions;

public sealed class ProviderException : LlmException
{
    public ProviderException(Exception innerException)
        : base("LLM provider request failed.", innerException)
    {
    }
}
