using System.ComponentModel.DataAnnotations;

namespace AgenticAI.Api.Contracts.Chat;

public sealed class ConversationRequestDto
{
    [Required]
    public IReadOnlyList<ConversationMessageDto> Messages { get; init; } = [];
}
