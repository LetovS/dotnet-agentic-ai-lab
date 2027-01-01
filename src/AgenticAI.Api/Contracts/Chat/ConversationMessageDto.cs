using System.ComponentModel.DataAnnotations;

namespace AgenticAI.Api.Contracts.Chat;

public sealed class ConversationMessageDto
{
    [Required]
    public string Role { get; init; } = string.Empty;

    [Required]
    public string Content { get; init; } = string.Empty;
}
