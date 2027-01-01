using Xunit;

namespace AgenticAI.Api.Tests.TestData.Chat;

public sealed class InvalidConversationRequestData
    : TheoryData<string, string>
{
    public InvalidConversationRequestData()
    {
        Add("""{}""", "Messages");

        Add(
            """{"messages":null}""",
            "Messages");

        Add(
            """{"messages":[]}""",
            "Messages");

        Add(
            """{"messages":[null,{"role":"user","content":"Hello"}]}""",
            "Messages[0]");

        Add(
            """{"messages":[{"role":"tool","content":"Test"},{"role":"user","content":"Hello"}]}""",
            "Messages[0].Role");

        Add(
            """{"messages":[{"role":"USER","content":"Hello"}]}""",
            "Messages[0].Role");

        Add(
            """{"messages":[{"content":"Hello"}]}""",
            "Messages[0].Role");

        Add(
            """{"messages":[{"role":"user"}]}""",
            "Messages[0].Content");

        Add(
            """{"messages":[{"role":"user","content":null}]}""",
            "Messages[0].Content");

        Add(
            """{"messages":[{"role":"user","content":"   "}]}""",
            "Messages[0].Content");

        Add(
            """{"messages":[{"role":"user","content":"Hello"},{"role":"system","content":"Instructions"},{"role":"user","content":"Continue"}]}""",
            "Messages[1].Role");

        Add(
            """{"messages":[{"role":"system","content":"First"},{"role":"system","content":"Second"},{"role":"user","content":"Hello"}]}""",
            "Messages[1].Role");

        Add(
            """{"messages":[{"role":"user","content":"Hello"},{"role":"assistant","content":"Hello"}]}""",
            "Messages[1].Role");
    }
}
