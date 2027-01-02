using AgenticAI.Api.Application.Chat.Exceptions;
using AgenticAI.Api.ErrorHandling;

namespace AgenticAI.Api.DI;

public static class ExceptionHandlingRegistration
{
    public static IServiceCollection AddExceptionHandling(
        this IServiceCollection services)
    {
        services.AddProblemDetails();

        services.AddExceptionHandler<
            LlmExceptionHandler<ProviderUnavailableException>>();

        services.AddExceptionHandler<
            LlmExceptionHandler<ModelUnavailableException>>();

        services.AddExceptionHandler<
            LlmExceptionHandler<ProviderOverloadedException>>();

        services.AddExceptionHandler<
            LlmExceptionHandler<ProviderTimeoutException>>();

        services.AddExceptionHandler<
            LlmExceptionHandler<InvalidProviderResponseException>>();

        services.AddExceptionHandler<
            LlmExceptionHandler<ProviderException>>();

        services.AddExceptionHandler<
            GlobalExceptionHandler>();

        return services;
    }
}
