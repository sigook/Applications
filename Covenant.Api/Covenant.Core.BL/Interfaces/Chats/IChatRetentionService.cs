namespace Covenant.Core.BL.Interfaces.Chats;

public interface IChatRetentionService
{
    Task<int> DeleteExpiredConversations();
}
