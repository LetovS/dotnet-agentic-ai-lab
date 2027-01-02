namespace AgenticAI.Api.Application.Chat.Exceptions;

public sealed class ModelUnavailableException : LlmException
{
    public ModelUnavailableException(Exception innerException)
        : base("Requested LLM model is unavailable.", innerException)
    {
    }
}
