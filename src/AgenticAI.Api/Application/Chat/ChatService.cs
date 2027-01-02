using System.Runtime.CompilerServices;

using AgenticAI.Api.Application.Chat.Exceptions;

using Microsoft.Extensions.AI;

namespace AgenticAI.Api.Application.Chat;

public sealed class ChatService : IChatService
{
    private readonly IChatClient _chatClient;

    public ChatService(IChatClient chatClient)
    {
        _chatClient = chatClient;
    }

    public Task<string> GetResponseAsync(
        string message,
        CancellationToken cancellationToken = default)
    {
        return GetResponseAsync(
            message,
            options: null,
            cancellationToken: cancellationToken);
    }

    public Task<string> GetResponseAsync(
        string message,
        GenerationOptions? options,
        CancellationToken cancellationToken = default)
    {
        var messages = new[]
        {
            new ConversationMessage(
                ConversationRole.User,
                message)
        };

        return GetConversationResponseAsync(
            messages,
            options,
            cancellationToken);
    }

    public Task<string> GetConversationResponseAsync(
        IReadOnlyList<ConversationMessage> messages,
        CancellationToken cancellationToken = default)
    {
        return GetConversationResponseAsync(
            messages,
            options: null,
            cancellationToken: cancellationToken);
    }

    public async Task<string> GetConversationResponseAsync(
        IReadOnlyList<ConversationMessage> messages,
        GenerationOptions? options,
        CancellationToken cancellationToken = default)
    {
        var chatMessages = messages
            .Select(MapMessage)
            .ToArray();

        var chatOptions = MapOptions(options);

        var response = await _chatClient.GetResponseAsync(
            chatMessages,
            chatOptions,
            cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(response.Text))
        {
            throw new InvalidProviderResponseException();
        }

        return response.Text;
    }

    public IAsyncEnumerable<string> GetStreamingResponseAsync(
        string message,
        GenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var messages = new[]
        {
        new ConversationMessage(
            ConversationRole.User,
            message)
    };

        return GetConversationStreamingResponseAsync(
            messages,
            options,
            cancellationToken);
    }

    public async IAsyncEnumerable<string>  GetConversationStreamingResponseAsync(
        IReadOnlyList<ConversationMessage> messages,
        GenerationOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var chatMessages = messages
            .Select(MapMessage)
            .ToArray();

        var chatOptions = MapOptions(options);

        var updates = _chatClient.GetStreamingResponseAsync(
            chatMessages,
            chatOptions,
            cancellationToken);

        var hasText = false;

        await foreach (var update in updates
            .WithCancellation(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var text = update.Text;

            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(text))
            {
                hasText = true;
            }

            yield return text;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!hasText)
        {
            throw new InvalidProviderResponseException();
        }
    }

    private static ChatMessage MapMessage(
        ConversationMessage message)
    {
        var role = message.Role switch
        {
            ConversationRole.System => ChatRole.System,
            ConversationRole.User => ChatRole.User,
            ConversationRole.Assistant => ChatRole.Assistant,

            _ => throw new ArgumentOutOfRangeException(
                nameof(message),
                message.Role,
                "Unsupported conversation role.")
        };

        return new ChatMessage(role, message.Content);
    }

    private static ChatOptions? MapOptions(
        GenerationOptions? options)
    {
        if (options is null or
            {
                Temperature: null,
                TopP: null,
                TopK: null,
                MaxOutputTokens: null,
                Seed: null
            })
        {
            return null;
        }

        return new ChatOptions
        {
            Temperature = (float?)options.Temperature,
            TopP = (float?)options.TopP,
            TopK = options.TopK,
            MaxOutputTokens = options.MaxOutputTokens,
            Seed = options.Seed
        };
    }
}
