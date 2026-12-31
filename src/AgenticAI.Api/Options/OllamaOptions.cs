using System.ComponentModel.DataAnnotations;

namespace AgenticAI.Api.Options;

public sealed class OllamaOptions
{
    public const string SECTION_NAME = "AI:Ollama";

    [Required(AllowEmptyStrings = false)]
    [Url]
    public string Endpoint { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false)]
    public string Model { get; set; } = string.Empty;
}
