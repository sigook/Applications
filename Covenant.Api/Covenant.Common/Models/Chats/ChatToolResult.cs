namespace Covenant.Common.Models.Chats;

public record ChatToolResult(string Content, bool IsError)
{
    public static ChatToolResult Ok(string content) => new(content, false);
    public static ChatToolResult Error(string content) => new(content, true);
}
