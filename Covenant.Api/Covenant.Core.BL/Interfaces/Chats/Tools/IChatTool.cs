using Covenant.Common.Entities.Chats;
using Covenant.Common.Models.Chats;
using System.Text.Json;

namespace Covenant.Core.BL.Interfaces.Chats.Tools;

public interface IChatTool
{
    ChatToolDefinition Definition { get; }
    string FailureMessage { get; }
    Task<ChatToolResult> Execute(ChatConversation conversation, IReadOnlyDictionary<string, JsonElement> input);
}
