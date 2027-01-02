namespace AgenticAI.Api.Application.Chat.Exceptions;

public sealed class InvalidProviderResponseException : LlmException
{
    public InvalidProviderResponseException(
        Exception? innerException = null)
        : base(
            "LLM provider returned an invalid response.",
            innerException)
    {
    }
}
