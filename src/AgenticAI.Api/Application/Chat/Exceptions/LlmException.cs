namespace AgenticAI.Api.Application.Chat.Exceptions;

public abstract class LlmException : Exception
{
    protected LlmException(
        string message,
        Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
