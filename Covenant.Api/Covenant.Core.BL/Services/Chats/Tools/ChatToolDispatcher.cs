using Covenant.Common.Entities.Chats;
using Covenant.Common.Models.Chats;
using Covenant.Core.BL.Interfaces.Chats.Tools;
using Microsoft.Extensions.Logging;

namespace Covenant.Core.BL.Services.Chats.Tools;

public class ChatToolDispatcher(IEnumerable<IChatTool> tools, ILogger<ChatToolDispatcher> logger) : IChatToolDispatcher
{
    private readonly IReadOnlyList<IChatTool> tools = [.. tools];

    public IReadOnlyList<ChatToolDefinition> Definitions => [.. tools.Select(t => t.Definition)];

    public async Task<ChatToolResult> Execute(ChatConversation conversation, ChatToolCall call)
    {
        var tool = tools.FirstOrDefault(t => t.Definition.Name == call.Name);
        if (tool is null) return ChatToolResult.Error($"Unknown tool: {call.Name}");

        try
        {
            return await tool.Execute(conversation, call.Input);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Chat tool failed. Tool={Tool} ConversationId={ConversationId}", call.Name, conversation.Id);
            return ChatToolResult.Error(tool.FailureMessage);
        }
    }
}
