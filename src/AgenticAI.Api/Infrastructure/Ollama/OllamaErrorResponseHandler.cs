using System.Net;
using System.Text.Json;

using OllamaSharp.Models.Exceptions;

namespace AgenticAI.Api.Infrastructure.Ollama;

public sealed class OllamaErrorResponseHandler : DelegatingHandler
{
    public OllamaErrorResponseHandler(
        HttpMessageHandler innerHandler)
        : base(innerHandler)
    {
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(
            request,
            cancellationToken);

        try
        {
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                var body = await response.Content
                    .ReadAsStringAsync(cancellationToken);

                var message = ExtractErrorMessage(body);

                if (message.Contains(
                    "does not support tools",
                    StringComparison.Ordinal))
                {
                    throw new ModelDoesNotSupportToolsException(
                        message);
                }

                throw new OllamaException(message);
            }

            response.EnsureSuccessStatusCode();

            return response;
        }
        catch
        {
            response.Dispose();

            throw;
        }
    }

    private static string ExtractErrorMessage(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);

            var root = document.RootElement;

            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("error", out var error) &&
                error.ValueKind == JsonValueKind.String)
            {
                return error.GetString() ?? string.Empty;
            }
        }
        catch (JsonException)
        {
            // The provider may return a non-JSON error body.
        }

        return body;
    }
}
