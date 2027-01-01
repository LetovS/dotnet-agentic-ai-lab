namespace AgenticAI.Api.Application.Chat;

public sealed class GenerationOptions
{
    public double? Temperature { get; init; }

    public double? TopP { get; init; }

    public int? TopK { get; init; }

    public int? MaxOutputTokens { get; init; }

    public int? Seed { get; init; }
}
