using AgenticAI.Api.Infrastructure.Ollama;
using AgenticAI.Api.Options;

using Microsoft.Extensions.Options;

using OllamaSharp;

namespace AgenticAI.Api.DI;

public static class OllamaRegistration
{
    public const string HTTP_CLIENT_KEY = "ollama";

    public static IServiceCollection AddOllamaChatClient(
        this IServiceCollection services)
    {
        services.AddKeyedSingleton<OllamaErrorResponseHandler>(
            HTTP_CLIENT_KEY,
            (serviceProvider, _) =>
            {
                var reliabilityOptions = serviceProvider
                    .GetRequiredService<IOptions<ReliabilityOptions>>()
                    .Value;

                var handler = new SocketsHttpHandler
                {
                    ConnectTimeout = TimeSpan.FromSeconds(
                        reliabilityOptions.ConnectTimeoutSeconds),

                    PooledConnectionLifetime =
                        TimeSpan.FromMinutes(5)
                };

                return new OllamaErrorResponseHandler(handler);
            });

        services.AddKeyedSingleton<HttpClient>(
            HTTP_CLIENT_KEY,
            (serviceProvider, _) =>
            {
                var options = serviceProvider
                    .GetRequiredService<IOptions<OllamaOptions>>()
                    .Value;

                var handler = serviceProvider
                    .GetRequiredKeyedService<OllamaErrorResponseHandler>(
                        HTTP_CLIENT_KEY);

                return new HttpClient(
                    handler,
                    disposeHandler: false)
                {
                    BaseAddress = new Uri(options.Endpoint),

                    Timeout = Timeout.InfiniteTimeSpan
                };
            });

        services.AddChatClient(
            serviceProvider =>
            {
                var options = serviceProvider
                    .GetRequiredService<IOptions<OllamaOptions>>()
                    .Value;

                var reliabilityOptions = serviceProvider
                    .GetRequiredService<IOptions<ReliabilityOptions>>()
                    .Value;

                var httpClient = serviceProvider
                    .GetRequiredKeyedService<HttpClient>(
                        HTTP_CLIENT_KEY);

                var ollamaClient = new OllamaApiClient(
                    httpClient,
                    options.Model);

                return OllamaChatClientPipeline.Create(
                    ollamaClient,
                    options.ContextLength,
                    requestTimeout: TimeSpan.FromSeconds(
                        reliabilityOptions.RequestTimeoutSeconds),
                    maxRetries: reliabilityOptions.MaxRetries,
                    retryDelay: TimeSpan.FromMilliseconds(
                        reliabilityOptions.RetryDelayMilliseconds));
            },
            ServiceLifetime.Singleton);

        return services;
    }
}
