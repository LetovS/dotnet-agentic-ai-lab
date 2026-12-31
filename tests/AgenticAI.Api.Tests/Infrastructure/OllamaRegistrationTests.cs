using AgenticAI.Api.DI;
using AgenticAI.Api.Options;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OllamaSharp;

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
        var ollamaClient = Assert.IsType<OllamaApiClient>(chatClient);

        Assert.Equal(new Uri(TEST_ENDPOINT), ollamaClient.Uri);
        Assert.Equal(TEST_MODEL, ollamaClient.SelectedModel);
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

    [Fact]
    public void AddAiOptions_InvalidEndpointScheme_ThrowsOptionsValidationException()
    {
        // Arrange
        using var serviceProvider = CreateServiceProvider(
            "ftp://127.0.0.1:11434",
            TEST_MODEL);

        // Act
        var exception = Assert.Throws<OptionsValidationException>(() =>
            serviceProvider
                .GetRequiredService<IOptions<OllamaOptions>>()
                .Value);

        // Assert
        Assert.Contains("absolute HTTP or HTTPS URL", exception.Message);
    }

    [Fact]
    public void AddAiOptions_EmptyModel_ThrowsOptionsValidationException()
    {
        // Arrange
        using var serviceProvider = CreateServiceProvider(
            TEST_ENDPOINT,
            string.Empty);

        // Act
        var exception = Assert.Throws<OptionsValidationException>(() =>
            serviceProvider
                .GetRequiredService<IOptions<OllamaOptions>>()
                .Value);

        // Assert
        Assert.Contains(nameof(OllamaOptions.Model), exception.Message);
    }

    [Fact]
    public async Task AddAiOptions_InvalidConfiguration_FailsAtStartup()
    {
        // Arrange
        var configuration = new Dictionary<string, string?>
        {
            [$"{OllamaOptions.SECTION_NAME}:Endpoint"] = "ftp://127.0.0.1:11434",
            [$"{OllamaOptions.SECTION_NAME}:Model"] = TEST_MODEL
        };

        using var host = new HostBuilder()
            .ConfigureAppConfiguration((_, builder) =>
                builder.AddInMemoryCollection(configuration))
            .ConfigureServices((_, services) =>
                services
                    .AddAiOptions()
                    .AddOllamaChatClient())
            .Build();

        // Act
        var exception = await Assert.ThrowsAsync<OptionsValidationException>(
            () => host.StartAsync(TestContext.Current.CancellationToken));

        // Assert
        Assert.Contains("absolute HTTP or HTTPS URL", exception.Message);
    }

    private static ServiceProvider CreateServiceProvider(
        string endpoint = TEST_ENDPOINT,
        string model = TEST_MODEL)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{OllamaOptions.SECTION_NAME}:Endpoint"] = endpoint,
                [$"{OllamaOptions.SECTION_NAME}:Model"] = model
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
