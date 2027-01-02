using System.Runtime.CompilerServices;

using AgenticAI.Api.Application.Chat.Exceptions;

using Microsoft.Extensions.AI;

using OllamaSharp.Models.Chat;

namespace AgenticAI.Api.Infrastructure.Ollama;

internal sealed class OllamaResponseValidationChatClient
    : DelegatingChatClient
{
    private const string INCOMPLETE_RESPONSE_MESSAGE =
        "IAsyncEnumerable<ChatResponseStream> did not yield " +
        "an item with Done=true. " +
        "The stream might be corrupted or incomplete.";

    public OllamaResponseValidationChatClient(
        IChatClient innerClient)
        : base(innerClient)
    {
    }

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var response = await base.GetResponseAsync(
                messages,
                options,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            if (response.RawRepresentation is not
                ChatResponseStream { Done: true })
            {
                throw new InvalidProviderResponseException();
            }

            return response;
        }
        catch (InvalidOperationException exception)
            when (string.Equals(
                exception.Message,
                INCOMPLETE_RESPONSE_MESSAGE,
                StringComparison.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();

            throw new InvalidProviderResponseException(exception);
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

        var completed = false;

        await foreach (var update in base
            .GetStreamingResponseAsync(
                messages,
                options,
                cancellationToken)
            .WithCancellation(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (completed)
            {
                throw new InvalidProviderResponseException();
            }

            if (update.RawRepresentation is not
                ChatResponseStream rawResponse)
            {
                throw new InvalidProviderResponseException();
            }

            completed = rawResponse.Done;

            yield return update;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!completed)
        {
            throw new InvalidProviderResponseException();
        }
    }
}
