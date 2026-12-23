using Covenant.Common.Entities.Chats;
using Covenant.Common.Repositories.Chats;
using Covenant.Infrastructure.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Covenant.Infrastructure.Repositories.Chats;

public class ChatRepository(CovenantContext context) : BaseRepository<CovenantContext>(context), IChatRepository
{
    public Task<ChatConversation> GetConversation(Guid id) =>
        Context.ChatConversations.Include(c => c.Messages).SingleOrDefaultAsync(c => c.Id == id);

    public Task<List<ChatConversation>> GetExpiredConversations(DateTime withoutOutcomeBefore, DateTime withOutcomeBefore, int take) =>
        Context.ChatConversations
            .Where(c => c.CompanyLeadSubmittedAt == null && c.CandidateSubmittedAt == null
                ? c.UpdatedAt < withoutOutcomeBefore
                : c.UpdatedAt < withOutcomeBefore)
            .OrderBy(c => c.UpdatedAt)
            .ThenBy(c => c.Id)
            .Take(take)
            .ToListAsync();
}
