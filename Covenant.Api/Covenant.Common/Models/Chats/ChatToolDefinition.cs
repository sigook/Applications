namespace Covenant.Common.Models.Chats;

public record ChatToolDefinition(string Name, string Description, IReadOnlyList<ChatToolParameter> Parameters);
