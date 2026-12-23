namespace Covenant.Common.Models.Chats;

public record ChatModelRequest(string SystemPrompt, IReadOnlyList<ChatPromptMessage> Messages, IReadOnlyList<ChatToolDefinition> Tools);
