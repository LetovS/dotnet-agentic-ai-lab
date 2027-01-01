using Xunit;

namespace AgenticAI.Api.Tests.TestData.Chat;

public sealed class InvalidGenerationOptionsRequestData
    : TheoryData<string, string, string>
{
    public InvalidGenerationOptionsRequestData()
    {
        foreach (var endpoint in new[]
        {
            "/api/chat",
            "/api/chat/conversation"
        })
        {
            // Data Annotations validation

            Add(
                endpoint,
                """{"temperature":-0.01}""",
                "Options.Temperature");

            Add(
                endpoint,
                """{"topP":1.01}""",
                "Options.TopP");

            Add(
                endpoint,
                """{"topK":101}""",
                "Options.TopK");

            Add(
                endpoint,
                """{"maxOutputTokens":1025}""",
                "Options.MaxOutputTokens");

            Add(
                endpoint,
                """{"seed":-1}""",
                "Options.Seed");

            // JSON deserialization errors

            Add(
                endpoint,
                """{"seed":2147483648}""",
                "$.options.seed");

            Add(
                endpoint,
                """{"topK":1.5}""",
                "$.options.topK");

            Add(
                endpoint,
                """{"temperature":"not-a-number"}""",
                "$.options.temperature");

            Add(
                endpoint,
                """[]""",
                "$.options");
        }
    }
}
