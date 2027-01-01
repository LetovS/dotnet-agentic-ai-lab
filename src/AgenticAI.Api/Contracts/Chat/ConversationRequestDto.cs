using System.ComponentModel.DataAnnotations;

namespace AgenticAI.Api.Contracts.Chat;

public sealed class ConversationRequestDto : IValidatableObject
{
    [Required]
    public IReadOnlyList<ConversationMessageDto> Messages { get; init; }
        = Array.Empty<ConversationMessageDto>();

    public GenerationOptionsDto? Options { get; init; }

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (Messages is null || Messages.Count == 0)
        {
            yield return new ValidationResult(
                "At least one message is required.",
                new[] { nameof(Messages) });

            yield break;
        }

        if (Messages.Count > ConversationLimits.MAX_MESSAGES)
        {
            yield return new ValidationResult(
                $"Conversation cannot contain more than " +
                $"{ConversationLimits.MAX_MESSAGES} messages.",
                new[] { nameof(Messages) });

            yield break;
        }

        long totalLength = 0;

        for (var index = 0; index < Messages.Count; index++)
        {
            var message = Messages[index];

            if (message is null)
            {
                yield return new ValidationResult(
                    "Message cannot be null.",
                    new[] { $"{nameof(Messages)}[{index}]" });

                continue;
            }

            if (message.Role == ConversationMessageRoles.SYSTEM &&
                index != 0)
            {
                yield return new ValidationResult(
                    "System message must be the first message.",
                    new[] { $"{nameof(Messages)}[{index}].Role" });
            }

            totalLength += message.Content?.Length ?? 0;
        }

        if (totalLength > ConversationLimits.MAX_TOTAL_LENGTH)
        {
            yield return new ValidationResult(
                $"Total conversation length cannot exceed " +
                $"{ConversationLimits.MAX_TOTAL_LENGTH} characters.",
                new[] { nameof(Messages) });
        }

        var lastMessage = Messages[^1];

        if (lastMessage is not null &&
            lastMessage.Role != ConversationMessageRoles.USER)
        {
            yield return new ValidationResult(
                "The last message must have the user role.",
                new[] { $"{nameof(Messages)}[{Messages.Count - 1}].Role" });
        }
    }
}
