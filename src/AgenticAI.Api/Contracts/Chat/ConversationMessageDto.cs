using System.ComponentModel.DataAnnotations;

namespace AgenticAI.Api.Contracts.Chat;

public sealed class ConversationMessageDto
{
    [Required]
    [AllowedValues(
        ConversationMessageRoles.SYSTEM,
        ConversationMessageRoles.USER,
        ConversationMessageRoles.ASSISTANT)]
    public string Role { get; init; } = string.Empty;

    [Required]
    [StringLength(ConversationLimits.MAX_MESSAGE_LENGTH)]
    public string Content { get; init; } = string.Empty;
}
