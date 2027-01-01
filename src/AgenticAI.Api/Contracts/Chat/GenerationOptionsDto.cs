using System.ComponentModel.DataAnnotations;

namespace AgenticAI.Api.Contracts.Chat;

public sealed class GenerationOptionsDto
{
    [Range(
        GenerationOptionsLimits.MIN_TEMPERATURE,
        GenerationOptionsLimits.MAX_TEMPERATURE)]
    public double? Temperature { get; init; }

    [Range(
        GenerationOptionsLimits.MIN_TOP_P,
        GenerationOptionsLimits.MAX_TOP_P)]
    public double? TopP { get; init; }

    [Range(
        GenerationOptionsLimits.MIN_TOP_K,
        GenerationOptionsLimits.MAX_TOP_K)]
    public int? TopK { get; init; }

    [Range(
        GenerationOptionsLimits.MIN_OUTPUT_TOKENS,
        GenerationOptionsLimits.MAX_OUTPUT_TOKENS)]
    public int? MaxOutputTokens { get; init; }

    [Range(
        GenerationOptionsLimits.MIN_SEED,
        GenerationOptionsLimits.MAX_SEED)]
    public int? Seed { get; init; }
}
