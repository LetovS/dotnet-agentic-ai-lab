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

                return new OllamaApiClient(
                    new Uri(options.Endpoint),
                    options.Model);
            },
            ServiceLifetime.Singleton);

        return services;
    }
}
