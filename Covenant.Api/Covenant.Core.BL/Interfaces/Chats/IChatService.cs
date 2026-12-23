using Covenant.Common.Enums;
using Covenant.Common.Functionals;
using Covenant.Common.Models.Chats;

namespace Covenant.Core.BL.Interfaces.Chats;

public interface IChatService
{
    Task<Result<ChatConversationModel>> StartConversation(ChatSite site);
    Task<Result<IAsyncEnumerable<ChatStreamEvent>>> SendMessage(Guid conversationId, string message, CancellationToken cancellationToken);
}
