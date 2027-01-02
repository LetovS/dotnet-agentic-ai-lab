using AgenticAI.Api.Infrastructure.Reliability;
using AgenticAI.Api.Options;

using Microsoft.Extensions.AI;

using OllamaSharp;
using OllamaSharp.Models;

namespace AgenticAI.Api.Infrastructure.Ollama;

public static class OllamaChatClientPipeline
{
    public static IChatClient Create(
        OllamaApiClient innerClient,
        int contextLength,
        TimeSpan? requestTimeout = null,
        int maxRetries = 0,
        TimeSpan? retryDelay = null)
    {
        var timeout = requestTimeout ??
            TimeSpan.FromSeconds(
                ReliabilityOptions.DEFAULT_REQUEST_TIMEOUT_SECONDS);

        var delay = retryDelay ??
            TimeSpan.FromMilliseconds(
                ReliabilityOptions.DEFAULT_RETRY_DELAY_MILLISECONDS);

        var serializerOptions =
            innerClient.IncomingJsonSerializerOptions;

        serializerOptions.Converters.Add(
            new OllamaChatResponseJsonConverter(
                serializerOptions));

        return ((IChatClient)innerClient)
            .AsBuilder()
            .Use(client =>
                new TimeoutChatClient(client, timeout))
            .Use(client =>
                new RetryChatClient(
                    client,
                    maxRetries,
                    delay,
                    OllamaRetryPolicy.CanRetry))
            .ConfigureOptions(options =>
            {
                options.AddOllamaOption(
                    OllamaOption.NumCtx,
                    contextLength);
            })
            .Use(client =>
                new OllamaExceptionMappingChatClient(client))
            .Use(client =>
                new OllamaResponseValidationChatClient(client))
            .Build();
    }
}
