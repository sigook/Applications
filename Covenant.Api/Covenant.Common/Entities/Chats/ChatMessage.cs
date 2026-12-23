using Covenant.Common.Enums;

namespace Covenant.Common.Entities.Chats;

public class ChatMessage
{
    private ChatMessage() { }

    internal ChatMessage(Guid chatConversationId, ChatRole role, string content, DateTime createdAt)
    {
        Id = Guid.NewGuid();
        ChatConversationId = chatConversationId;
        Role = role;
        Content = content;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid ChatConversationId { get; private set; }
    public ChatRole Role { get; private set; }
    public string Content { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }
}
