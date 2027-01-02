using System.Runtime.CompilerServices;

using Microsoft.Extensions.AI;

namespace AgenticAI.Api.Infrastructure.Ollama;

internal sealed class OllamaExceptionMappingChatClient
    : DelegatingChatClient
{
    public OllamaExceptionMappingChatClient(
        IChatClient innerClient)
        : base(innerClient)
    {
    }

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var response = await base.GetResponseAsync(
                messages,
                options,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            return response;
        }
        catch (Exception exception)
            when (OllamaExceptionMapper.CanMap(exception))
        {
            cancellationToken.ThrowIfCancellationRequested();

            throw OllamaExceptionMapper.Map(exception);
        }
    }

    public override async IAsyncEnumerable<ChatResponseUpdate>
        GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation]
            CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await using var enumerator = base
            .GetStreamingResponseAsync(
                messages,
                options,
                cancellationToken)
            .GetAsyncEnumerator(cancellationToken);

        while (true)
        {
            ChatResponseUpdate update;

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!await enumerator.MoveNextAsync())
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    break;
                }

                cancellationToken.ThrowIfCancellationRequested();

                update = enumerator.Current;
            }
            catch (Exception exception)
                when (OllamaExceptionMapper.CanMap(exception))
            {
                cancellationToken.ThrowIfCancellationRequested();

                throw OllamaExceptionMapper.Map(exception);
            }

            yield return update;
        }
    }
}
