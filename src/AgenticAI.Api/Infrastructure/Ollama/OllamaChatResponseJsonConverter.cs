using System.Text.Json;
using System.Text.Json.Serialization;

using OllamaSharp.Models.Chat;
using OllamaSharp.Models.Exceptions;

namespace AgenticAI.Api.Infrastructure.Ollama;

internal sealed class OllamaChatResponseJsonConverter
    : JsonConverter<ChatResponseStream>
{
    private readonly JsonSerializerOptions _serializerOptions;

    public OllamaChatResponseJsonConverter(
        JsonSerializerOptions serializerOptions)
    {
        _serializerOptions =
            new JsonSerializerOptions(serializerOptions);
    }

    public override bool HandleNull => true;

    public override ChatResponseStream Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        using var document =
            JsonDocument.ParseValue(ref reader);

        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException(
                "Expected an Ollama response object.");
        }

        if (root.TryGetProperty("error", out var error))
        {
            if (error.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(error.GetString()))
            {
                throw new OllamaException(error.GetString()!);
            }

            throw new JsonException(
                "Invalid Ollama error response.");
        }

        if (!root.TryGetProperty("done", out var done) ||
            done.ValueKind is not
                (JsonValueKind.True or JsonValueKind.False))
        {
            throw new JsonException(
                "Missing or invalid completion flag.");
        }

        if (!root.TryGetProperty("message", out var message) ||
            message.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException(
                "Missing or invalid chat message.");
        }

        return root.Deserialize<ChatResponseStream>(
            _serializerOptions)
            ?? throw new JsonException(
                "Unable to deserialize Ollama response.");
    }

    public override void Write(
        Utf8JsonWriter writer,
        ChatResponseStream value,
        JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(
            writer,
            value,
            _serializerOptions);
    }
}
