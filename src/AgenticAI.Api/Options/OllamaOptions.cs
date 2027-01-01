using System.ComponentModel.DataAnnotations;

namespace AgenticAI.Api.Options;

public sealed class OllamaOptions
{
    public const string SECTION_NAME = "AI:Ollama";

    public const int DEFAULT_CONTEXT_LENGTH = 4096;

    public const int MIN_CONTEXT_LENGTH = 1024;

    public const int MAX_CONTEXT_LENGTH = 32768;

    [Required(AllowEmptyStrings = false)]
    [Url]
    public string Endpoint { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false)]
    public string Model { get; set; } = string.Empty;

    [Range(MIN_CONTEXT_LENGTH, MAX_CONTEXT_LENGTH)]
    public int ContextLength { get; set; } = DEFAULT_CONTEXT_LENGTH;
}
