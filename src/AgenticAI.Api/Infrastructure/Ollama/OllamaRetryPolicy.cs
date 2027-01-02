using System.Net;
using System.Net.Sockets;

using AgenticAI.Api.Application.Chat.Exceptions;

namespace AgenticAI.Api.Infrastructure.Ollama;

internal static class OllamaRetryPolicy
{
    public static bool CanRetry(LlmException exception)
    {
        return exception switch
        {
            ProviderOverloadedException
            {
                InnerException: HttpRequestException
                {
                    StatusCode: HttpStatusCode.ServiceUnavailable
                }
            } => true,

            ProviderUnavailableException
            {
                InnerException: HttpRequestException
                {
                    StatusCode: null,
                    HttpRequestError: HttpRequestError.ConnectionError,
                    InnerException: SocketException
                    {
                        SocketErrorCode: SocketError.ConnectionRefused
                    }
                }
            } => true,

            _ => false
        };
    }
}
