using AgenticAI.Api.Options;

namespace AgenticAI.Api.DI;

public static class OptionsRegistration
{
    public static IServiceCollection AddAiOptions(this IServiceCollection services)
    {
        services.AddOptions<OllamaOptions>()
            .BindConfiguration(OllamaOptions.SECTION_NAME)
            .ValidateDataAnnotations()
            .Validate(
                options => Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint)
                    && (endpoint.Scheme == Uri.UriSchemeHttp || endpoint.Scheme == Uri.UriSchemeHttps)
                    && !string.IsNullOrWhiteSpace(endpoint.Host),
                $"{OllamaOptions.SECTION_NAME}:Endpoint must be an absolute HTTP or HTTPS URL.")
            .ValidateOnStart();

        return services;
    }
}
