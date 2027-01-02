using AgenticAI.Api.DI;
using AgenticAI.Api.Infrastructure.Ollama;
using AgenticAI.Api.Tests.Fakes;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AgenticAI.Api.Tests.Infrastructure;

public sealed class ReliabilityApiFactory
    : WebApplicationFactory<Program>
{
    private readonly ScriptedOllamaHttpMessageHandler _handler;

    private readonly int _maxRetries;
    private readonly int _requestTimeoutSeconds;
    private readonly int _retryDelayMilliseconds;
    private readonly string _environment;

    public ReliabilityApiFactory(
        ScriptedOllamaHttpMessageHandler handler,
        int maxRetries = 1,
        int requestTimeoutSeconds = 30,
        int retryDelayMilliseconds = 10,
        string environment = "Production")
    {
        _handler = handler;
        _maxRetries = maxRetries;
        _requestTimeoutSeconds = requestTimeoutSeconds;
        _retryDelayMilliseconds = retryDelayMilliseconds;
        _environment = environment;
    }

    protected override void ConfigureWebHost(
        IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["AI:Ollama:Endpoint"] =
                        "http://127.0.0.1:1",

                    ["AI:Ollama:Model"] =
                        "qwen2.5:3b",

                    ["AI:Ollama:ContextLength"] =
                        "8192",

                    ["AI:Reliability:RequestTimeoutSeconds"] =
                        _requestTimeoutSeconds.ToString(),

                    ["AI:Reliability:ConnectTimeoutSeconds"] =
                        "1",

                    ["AI:Reliability:MaxRetries"] =
                        _maxRetries.ToString(),

                    ["AI:Reliability:RetryDelayMilliseconds"] =
                        _retryDelayMilliseconds.ToString()
                });
        });

        builder.ConfigureTestServices(services =>
        {
            var descriptor = services.Single(item =>
                item.ServiceType ==
                    typeof(OllamaErrorResponseHandler) &&
                item.IsKeyedService &&
                Equals(
                    item.ServiceKey,
                    OllamaRegistration.HTTP_CLIENT_KEY));

            services.Remove(descriptor);

            services.AddKeyedSingleton<OllamaErrorResponseHandler>(
                OllamaRegistration.HTTP_CLIENT_KEY,
                (_, _) => new OllamaErrorResponseHandler(
                    _handler));
        });
    }
}
