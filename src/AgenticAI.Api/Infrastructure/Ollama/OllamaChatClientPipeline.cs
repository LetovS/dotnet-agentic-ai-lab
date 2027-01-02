using Microsoft.Extensions.AI;

using OllamaSharp;
using OllamaSharp.Models;

namespace AgenticAI.Api.Infrastructure.Ollama;

public static class OllamaChatClientPipeline
{
    public static IChatClient Create(
        OllamaApiClient innerClient,
        int contextLength)
    {
        return ((IChatClient)innerClient)
            .AsBuilder()
            .ConfigureOptions(options =>
            {
                options.AddOllamaOption(
                    OllamaOption.NumCtx,
                    contextLength);
            })
            .Use(client =>
                new OllamaExceptionMappingChatClient(client))
            .Build();
    }
}
