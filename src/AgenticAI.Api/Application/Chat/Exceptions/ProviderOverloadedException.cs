namespace AgenticAI.Api.Application.Chat.Exceptions;

public sealed class ProviderOverloadedException : LlmException
{
    public ProviderOverloadedException(Exception innerException)
        : base("LLM provider is overloaded.", innerException)
    {
    }
}
