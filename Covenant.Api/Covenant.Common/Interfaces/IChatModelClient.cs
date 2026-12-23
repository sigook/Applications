using Covenant.Common.Models.Chats;

namespace Covenant.Common.Interfaces;

public interface IChatModelClient
{
    IAsyncEnumerable<string> StreamReply(ChatModelRequest request, Func<ChatToolCall, Task<ChatToolResult>> executeTool, CancellationToken cancellationToken);
    Task<ChatResumeDetails> ReadResume(byte[] pdf, CancellationToken cancellationToken);
}
