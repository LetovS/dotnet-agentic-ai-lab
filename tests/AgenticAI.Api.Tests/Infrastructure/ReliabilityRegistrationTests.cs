using AgenticAI.Api.DI;
using AgenticAI.Api.Options;
using AgenticAI.Api.Tests.TestData.Reliability;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Xunit;

namespace AgenticAI.Api.Tests.Infrastructure;

public sealed class ReliabilityRegistrationTests
{
    [Fact]
    public void AddAiOptions_ReliabilitySectionIsMissing_UsesDefaults()
    {
        // Arrange
        using var host = CreateHost();

        // Act
        var options = host.Services
            .GetRequiredService<IOptions<ReliabilityOptions>>()
            .Value;

        // Assert
        Assert.Equal(180, options.RequestTimeoutSeconds);
        Assert.Equal(5, options.ConnectTimeoutSeconds);
        Assert.Equal(1, options.MaxRetries);
        Assert.Equal(250, options.RetryDelayMilliseconds);
    }

    [Theory]
    [InlineData(240, 10, 2, 500)]
    [InlineData(1, 1, 0, 1)]
    [InlineData(900, 60, 2, 5000)]
    public void AddAiOptions_ValidConfiguration_IsBound(
        int requestTimeout,
        int connectTimeout,
        int maxRetries,
        int retryDelay)
    {
        // Arrange
        var configuration = new Dictionary<string, string?>
        {
            [$"{ReliabilityOptions.SECTION_NAME}:RequestTimeoutSeconds"]
                = requestTimeout.ToString(),

            [$"{ReliabilityOptions.SECTION_NAME}:ConnectTimeoutSeconds"]
                = connectTimeout.ToString(),

            [$"{ReliabilityOptions.SECTION_NAME}:MaxRetries"]
                = maxRetries.ToString(),

            [$"{ReliabilityOptions.SECTION_NAME}:RetryDelayMilliseconds"]
                = retryDelay.ToString()
        };

        using var host = CreateHost(configuration);

        // Act
        var options = host.Services
            .GetRequiredService<IOptions<ReliabilityOptions>>()
            .Value;

        // Assert
        Assert.Equal(requestTimeout, options.RequestTimeoutSeconds);
        Assert.Equal(connectTimeout, options.ConnectTimeoutSeconds);
        Assert.Equal(maxRetries, options.MaxRetries);
        Assert.Equal(retryDelay, options.RetryDelayMilliseconds);
    }

    [Theory]
    [ClassData(typeof(InvalidReliabilityOptionsData))]
    public void AddAiOptions_InvalidConfiguration_ThrowsOptionsValidationException(
        string propertyName,
        int value)
    {
        // Arrange
        var configuration = new Dictionary<string, string?>
        {
            [$"{ReliabilityOptions.SECTION_NAME}:{propertyName}"]
                = value.ToString()
        };

        using var host = CreateHost(configuration);

        // Act
        var exception = Assert.Throws<OptionsValidationException>(
            () => host.Services
                .GetRequiredService<IOptions<ReliabilityOptions>>()
                .Value);

        // Assert
        Assert.Contains(propertyName, exception.Message);
    }

    [Fact]
    public void AddAiOptions_ConnectTimeoutExceedsRequestTimeout_ThrowsOptionsValidationException()
    {
        // Arrange
        var configuration = new Dictionary<string, string?>
        {
            [$"{ReliabilityOptions.SECTION_NAME}:RequestTimeoutSeconds"] = "10",
            [$"{ReliabilityOptions.SECTION_NAME}:ConnectTimeoutSeconds"] = "15"
        };

        using var host = CreateHost(configuration);

        // Act
        var exception = Assert.Throws<OptionsValidationException>(
            () => host.Services
                .GetRequiredService<IOptions<ReliabilityOptions>>()
                .Value);

        // Assert
        Assert.Contains(
            "must not exceed RequestTimeoutSeconds",
            exception.Message);
    }

    [Fact]
    public async Task AddAiOptions_InvalidReliabilityConfiguration_FailsAtStartup()
    {
        // Arrange
        var configuration = new Dictionary<string, string?>
        {
            [$"{ReliabilityOptions.SECTION_NAME}:MaxRetries"] = "-1"
        };

        using var host = CreateHost(configuration);

        // Act
        var exception = await Assert.ThrowsAsync<OptionsValidationException>(
            () => host.StartAsync(
                TestContext.Current.CancellationToken));

        // Assert
        Assert.Contains(
            nameof(ReliabilityOptions.MaxRetries),
            exception.Message);
    }

    private static IHost CreateHost(
        Dictionary<string, string?>? reliabilityConfiguration = null)
    {
        var configuration = new Dictionary<string, string?>
        {
            [$"{OllamaOptions.SECTION_NAME}:Endpoint"]
                = "http://127.0.0.1:11434",

            [$"{OllamaOptions.SECTION_NAME}:Model"]
                = "qwen2.5:3b"
        };

        if (reliabilityConfiguration is not null)
        {
            foreach (var item in reliabilityConfiguration)
            {
                configuration[item.Key] = item.Value;
            }
        }

        return new HostBuilder()
            .ConfigureAppConfiguration((_, builder) =>
                builder.AddInMemoryCollection(configuration))
            .ConfigureServices((_, services) =>
                services.AddAiOptions())
            .Build();
    }
}
