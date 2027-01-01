using System.Net;
using System.Text;
using System.Text.Json;

namespace AgenticAI.Api.Tests.Fakes;

public sealed class OllamaHttpMessageHandler : HttpMessageHandler
{
    public JsonElement RequestBody { get; private set; }

    public Uri? RequestUri { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        RequestUri = request.RequestUri;

        var json = await request.Content!
            .ReadAsStringAsync(cancellationToken);

        using var document = JsonDocument.Parse(json);

        RequestBody = document.RootElement.Clone();

        const string responseJson = """
            {
                "model": "qwen2.5:3b",
                "created_at": "2027-01-01T10:00:00Z",
                "message": {
                    "role": "assistant",
                    "content": "Test response"
                },
                "done": true,
                "done_reason": "stop",
                "total_duration": 100000000,
                "load_duration": 10000000,
                "prompt_eval_count": 5,
                "prompt_eval_duration": 20000000,
                "eval_count": 3,
                "eval_duration": 70000000
            }
            """;

        var isStreaming =
            !RequestBody.TryGetProperty("stream", out var stream) ||
            stream.GetBoolean();

        var responseBody = JsonSerializer.Serialize(
            JsonSerializer.Deserialize<JsonElement>(responseJson));

        if (isStreaming)
        {
            responseBody += "\n";
        }

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            RequestMessage = request,
            Content = new StringContent(
                responseBody,
                Encoding.UTF8,
                isStreaming
                    ? "application/x-ndjson"
                    : "application/json")
        };
    }
}
