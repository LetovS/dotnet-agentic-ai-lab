using AgenticAI.Api.Application.Chat.Exceptions;

using Microsoft.Extensions.AI;

namespace AgenticAI.Api.Infrastructure.Reliability;

internal sealed class RetryChatClient : DelegatingChatClient
{
    private readonly int _maxRetries;
    private readonly TimeSpan _retryDelay;
    private readonly Func<LlmException, bool> _canRetry;

    public RetryChatClient(
        IChatClient innerClient,
        int maxRetries,
        TimeSpan retryDelay,
        Func<LlmException, bool> canRetry)
        : base(innerClient)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxRetries);

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(retryDelay, TimeSpan.Zero);

        ArgumentNullException.ThrowIfNull(canRetry);

        _maxRetries = maxRetries;
        _retryDelay = retryDelay;
        _canRetry = canRetry;
    }

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var requestMessages = messages.ToArray();

        var retriesPerformed = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var response = await base.GetResponseAsync(
                    requestMessages,
                    options?.Clone(),
                    cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                return response;
            }
            catch (LlmException exception)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (retriesPerformed >= _maxRetries ||
                    !_canRetry(exception))
                {
                    throw;
                }

                retriesPerformed++;

                await Task.Delay(
                    _retryDelay,
                    cancellationToken);
            }
        }
    }
}
