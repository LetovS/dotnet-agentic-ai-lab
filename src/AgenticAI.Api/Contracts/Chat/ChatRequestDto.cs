using System.ComponentModel.DataAnnotations;

namespace AgenticAI.Api.Contracts.Chat;

public sealed class ChatRequestDto
{
    [Required]
    public string Message { get; init; } = string.Empty;

    public GenerationOptionsDto? Options { get; init; }
}
