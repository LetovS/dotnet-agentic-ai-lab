using AgenticAI.Api.Application.Chat.Exceptions;

using Xunit;

namespace AgenticAI.Api.Tests.TestData.Reliability;

public static class ChatErrorCases
{
    public const string PRIVATE_MESSAGE =
        "Private upstream diagnostic information.";

    private static readonly (
        string Kind,
        int Status,
        string Code,
        string Message)[] _cases =
    [
        (
            "unavailable",
            503,
            "provider_unavailable",
            "LLM provider is unavailable."
        ),
        (
            "model",
            503,
            "model_unavailable",
            "Requested LLM model is unavailable."
        ),
        (
            "overloaded",
            503,
            "provider_overloaded",
            "LLM provider is overloaded."
        ),
        (
            "timeout",
            504,
            "provider_timeout",
            "LLM generation timed out."
        ),
        (
            "invalid_response",
            502,
            "invalid_provider_response",
            "LLM provider returned an invalid response."
        ),
        (
            "provider_error",
            502,
            "provider_error",
            "LLM provider request failed."
        ),
        (
            "unexpected",
            500,
            "internal_error",
            "An unexpected error occurred."
        ),
        (
            "unexpected_cancellation",
            500,
            "internal_error",
            "An unexpected error occurred."
        )
    ];

    public static TheoryData<string, string, int, string, string>
        BeforeResponse
    {
        get
        {
            var data =
                new TheoryData<string, string, int, string, string>();

            string[] endpoints =
            [
                "/api/chat",
                "/api/chat/conversation",
                "/api/chat/stream",
                "/api/chat/conversation/stream"
            ];

            foreach (var endpoint in endpoints)
            {
                foreach (var item in _cases)
                {
                    data.Add(
                        endpoint,
                        item.Kind,
                        item.Status,
                        item.Code,
                        item.Message);
                }
            }

            return data;
        }
    }

    public static TheoryData<string, string, string, string>
        AfterResponse
    {
        get
        {
            var data =
                new TheoryData<string, string, string, string>();

            string[] endpoints =
            [
                "/api/chat/stream",
                "/api/chat/conversation/stream"
            ];

            foreach (var endpoint in endpoints)
            {
                foreach (var item in _cases)
                {
                    data.Add(
                        endpoint,
                        item.Kind,
                        item.Code,
                        item.Message);
                }
            }

            return data;
        }
    }

    public static Exception CreateException(string kind)
    {
        var inner = new InvalidOperationException(
            PRIVATE_MESSAGE);

        return kind switch
        {
            "unavailable" =>
                new ProviderUnavailableException(inner),

            "model" =>
                new ModelUnavailableException(inner),

            "overloaded" =>
                new ProviderOverloadedException(inner),

            "timeout" =>
                new ProviderTimeoutException(
                    new OperationCanceledException(
                        PRIVATE_MESSAGE)),

            "invalid_response" =>
                new InvalidProviderResponseException(inner),

            "provider_error" =>
                new ProviderException(inner),

            "unexpected" => inner,

            "unexpected_cancellation" =>
                new OperationCanceledException(
                    PRIVATE_MESSAGE),

            _ => throw new ArgumentOutOfRangeException(
                nameof(kind))
        };
    }
}
