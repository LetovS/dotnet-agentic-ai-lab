using AgenticAI.Api.Options;

namespace AgenticAI.Api.DI;

public static class OptionsRegistration
{
    public static IServiceCollection AddAiOptions(this IServiceCollection services)
    {
        services.AddOptions<OllamaOptions>()
            .BindConfiguration(OllamaOptions.SECTION_NAME)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services;
    }
}
