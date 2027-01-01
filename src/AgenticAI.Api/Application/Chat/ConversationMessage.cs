namespace AgenticAI.Api.Application.Chat;

public sealed class ConversationMessage
{
    public ConversationRole Role { get; }

    public string Content { get; }

    public ConversationMessage(
        ConversationRole role,
        string content)
    {
        Role = role;
        Content = content;
    }
}
