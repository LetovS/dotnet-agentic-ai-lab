using System.Net;
using System.Text.Json;

using AgenticAI.Api.Application.Chat.Exceptions;

using OllamaSharp.Models.Exceptions;

namespace AgenticAI.Api.Infrastructure.Ollama;

internal static class OllamaExceptionMapper
{
    public static bool CanMap(Exception exception)
    {
        return exception is HttpRequestException
            or OllamaException
            or JsonException
            or IOException;
    }

    public static LlmException Map(Exception exception)
    {
        return exception switch
        {
            HttpRequestException httpException =>
                MapHttpException(httpException),

            OllamaException ollamaException =>
                new ProviderException(ollamaException),

            JsonException jsonException =>
                new InvalidProviderResponseException(jsonException),

            IOException ioException =>
                new ProviderException(ioException),

            _ => throw new ArgumentException(
                "Unsupported provider exception.",
                nameof(exception))
        };
    }

    private static LlmException MapHttpException(
        HttpRequestException exception)
    {
        return exception.StatusCode switch
        {
            HttpStatusCode.NotFound =>
                new ModelUnavailableException(exception),

            HttpStatusCode.TooManyRequests
                or HttpStatusCode.ServiceUnavailable =>
                new ProviderOverloadedException(exception),

            null when exception.HttpRequestError is
                HttpRequestError.ConnectionError
                or HttpRequestError.NameResolutionError =>
                new ProviderUnavailableException(exception),

            _ => new ProviderException(exception)
        };
    }
}
