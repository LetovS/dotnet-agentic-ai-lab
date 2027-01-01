using AgenticAI.Api.Infrastructure.Ollama;
using AgenticAI.Api.Options;

using Microsoft.Extensions.Options;

using OllamaSharp;

namespace AgenticAI.Api.DI;

public static class OllamaRegistration
{
    public static IServiceCollection AddOllamaChatClient(
        this IServiceCollection services)
    {
        services.AddChatClient(
            serviceProvider =>
            {
                var options = serviceProvider
                    .GetRequiredService<IOptions<OllamaOptions>>()
                    .Value;

                var ollamaClient = new OllamaApiClient(
                    new Uri(options.Endpoint),
                    options.Model);

                return OllamaChatClientPipeline.Create(
                    ollamaClient,
                    options.ContextLength);
            },
            ServiceLifetime.Singleton);

        return services;
    }
}
