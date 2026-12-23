using Covenant.Common.Entities.Chats;
using Covenant.Common.Models.Chats;

namespace Covenant.Core.BL.Interfaces.Chats.Tools;

public interface IChatToolDispatcher
{
    IReadOnlyList<ChatToolDefinition> Definitions { get; }
    Task<ChatToolResult> Execute(ChatConversation conversation, ChatToolCall call);
}
