using System.Runtime.CompilerServices;

using AgenticAI.Api.Application.Chat.Exceptions;

using Microsoft.Extensions.AI;

namespace AgenticAI.Api.Infrastructure.Reliability;

internal sealed class TimeoutChatClient : DelegatingChatClient
{
    private readonly TimeSpan _requestTimeout;

    public TimeoutChatClient(
        IChatClient innerClient,
        TimeSpan requestTimeout)
        : base(innerClient)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(requestTimeout, TimeSpan.Zero);

        _requestTimeout = requestTimeout;
    }

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var timeoutSource =
            new CancellationTokenSource(_requestTimeout);

        using var linkedSource =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                timeoutSource.Token);

        try
        {
            var response = await base.GetResponseAsync(
                messages,
                options,
                linkedSource.Token);

            linkedSource.Token.ThrowIfCancellationRequested();

            return response;
        }
        catch (OperationCanceledException exception)
        {
            HandleCancellation(
                exception,
                cancellationToken,
                timeoutSource.Token);

            throw;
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

        using var timeoutSource =
            new CancellationTokenSource(_requestTimeout);

        using var linkedSource =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                timeoutSource.Token);

        IAsyncEnumerator<ChatResponseUpdate> enumerator;

        try
        {
            enumerator = base
                .GetStreamingResponseAsync(
                    messages,
                    options,
                    linkedSource.Token)
                .GetAsyncEnumerator(linkedSource.Token);
        }
        catch (OperationCanceledException exception)
        {
            HandleCancellation(
                exception,
                cancellationToken,
                timeoutSource.Token);

            throw;
        }

        await using var ownedEnumerator = enumerator;

        while (true)
        {
            ChatResponseUpdate update;

            try
            {
                linkedSource.Token.ThrowIfCancellationRequested();

                var hasNext =
                    await ownedEnumerator.MoveNextAsync();

                linkedSource.Token.ThrowIfCancellationRequested();

                if (!hasNext)
                {
                    break;
                }

                update = ownedEnumerator.Current;
            }
            catch (OperationCanceledException exception)
            {
                HandleCancellation(
                    exception,
                    cancellationToken,
                    timeoutSource.Token);

                throw;
            }

            yield return update;
        }
    }

    private static void HandleCancellation(
        OperationCanceledException exception,
        CancellationToken callerToken,
        CancellationToken timeoutToken)
    {
        callerToken.ThrowIfCancellationRequested();

        if (timeoutToken.IsCancellationRequested ||
            exception.InnerException is TimeoutException)
        {
            throw new ProviderTimeoutException(exception);
        }
    }
}
