using Covenant.Common.Enums;

namespace Covenant.Common.Models.Chats;

public record ChatPromptMessage(ChatRole Role, string Content);
