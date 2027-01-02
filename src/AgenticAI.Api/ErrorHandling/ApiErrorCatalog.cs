using System.Diagnostics;

using AgenticAI.Api.Application.Chat.Exceptions;

namespace AgenticAI.Api.ErrorHandling;

internal static class ApiErrorCatalog
{
    public static ApiError InternalError { get; } = new(
        StatusCodes.Status500InternalServerError,
        "internal_error",
        "An unexpected error occurred.");

    public static ApiError Resolve(Exception exception)
    {
        return exception switch
        {
            ProviderUnavailableException => new ApiError(
                StatusCodes.Status503ServiceUnavailable,
                "provider_unavailable",
                "LLM provider is unavailable."),

            ModelUnavailableException => new ApiError(
                StatusCodes.Status503ServiceUnavailable,
                "model_unavailable",
                "Requested LLM model is unavailable."),

            ProviderOverloadedException => new ApiError(
                StatusCodes.Status503ServiceUnavailable,
                "provider_overloaded",
                "LLM provider is overloaded."),

            ProviderTimeoutException => new ApiError(
                StatusCodes.Status504GatewayTimeout,
                "provider_timeout",
                "LLM generation timed out."),

            InvalidProviderResponseException => new ApiError(
                StatusCodes.Status502BadGateway,
                "invalid_provider_response",
                "LLM provider returned an invalid response."),

            ProviderException => new ApiError(
                StatusCodes.Status502BadGateway,
                "provider_error",
                "LLM provider request failed."),

            _ => InternalError
        };
    }

    public static string GetTraceId(HttpContext context)
    {
        return Activity.Current?.Id
            ?? context.TraceIdentifier;
    }
}
