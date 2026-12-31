using AgenticAI.Api.DI;
using AgenticAI.Api.Options;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Xunit;

namespace AgenticAI.Api.Tests.Infrastructure;

public sealed class OllamaRegistrationTests
{
    private const string TEST_ENDPOINT = "http://127.0.0.1:1";
    private const string TEST_MODEL = "qwen2.5:3b";

    [Fact]
    public void AddAiOptions_ConfigurationIsBound()
    {
        // Arrange
        using var serviceProvider = CreateServiceProvider();

        // Act
        var options = serviceProvider
            .GetRequiredService<IOptions<OllamaOptions>>()
            .Value;

        // Assert
        Assert.Equal(TEST_ENDPOINT, options.Endpoint);
        Assert.Equal(TEST_MODEL, options.Model);
    }

    [Fact]
    public void AddOllamaChatClient_RegistersIChatClient()
    {
        // Arrange
        using var serviceProvider = CreateServiceProvider();

        // Act
        var chatClient = serviceProvider
            .GetRequiredService<IChatClient>();

        // Assert
        Assert.NotNull(chatClient);
    }

    [Fact]
    public void AddOllamaChatClient_UsesSingletonLifetime()
    {
        // Arrange
        using var serviceProvider = CreateServiceProvider();

        // Act
        var firstClient = serviceProvider
            .GetRequiredService<IChatClient>();

        var secondClient = serviceProvider
            .GetRequiredService<IChatClient>();

        // Assert
        Assert.Same(firstClient, secondClient);
    }

    private static ServiceProvider CreateServiceProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{OllamaOptions.SECTION_NAME}:Endpoint"] = TEST_ENDPOINT,
                [$"{OllamaOptions.SECTION_NAME}:Model"] = TEST_MODEL
            })
            .Build();

        var services = new ServiceCollection();

        services.AddLogging();

        services.AddSingleton<IConfiguration>(configuration);

        services
            .AddAiOptions()
            .AddOllamaChatClient();

        return services.BuildServiceProvider(
            validateScopes: true);
    }
}
