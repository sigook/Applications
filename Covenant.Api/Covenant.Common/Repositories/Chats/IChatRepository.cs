using Covenant.Common.Entities.Chats;

namespace Covenant.Common.Repositories.Chats;

public interface IChatRepository : IBaseRepository
{
    Task<ChatConversation> GetConversation(Guid id);
    Task<List<ChatConversation>> GetExpiredConversations(DateTime withoutOutcomeBefore, DateTime withOutcomeBefore, int take);
}
