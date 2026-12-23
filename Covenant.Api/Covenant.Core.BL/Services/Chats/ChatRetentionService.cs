using Covenant.Common.Configuration;
using Covenant.Common.Interfaces.Storage;
using Covenant.Common.Repositories.Chats;
using Covenant.Core.BL.Interfaces.Chats;
using Microsoft.Extensions.Options;

namespace Covenant.Core.BL.Services.Chats;

public class ChatRetentionService(
    IChatRepository chatRepository,
    IFilesContainer filesContainer,
    IOptions<ChatConfiguration> chatOptions,
    TimeProvider timeProvider) : IChatRetentionService
{
    public const int BatchSize = 200;
    public const int MaxBatches = 50;

    private readonly ChatConfiguration configuration = chatOptions.Value;

    public async Task<int> DeleteExpiredConversations()
    {
        var now = timeProvider.GetLocalNow().DateTime;
        var withoutOutcomeBefore = now.AddDays(-configuration.RetentionDaysWithoutOutcome);
        var withOutcomeBefore = now.AddDays(-configuration.RetentionDaysWithOutcome);
        var deleted = 0;

        for (var batch = 0; batch < MaxBatches; batch++)
        {
            var expired = await chatRepository.GetExpiredConversations(withoutOutcomeBefore, withOutcomeBefore, BatchSize);
            if (expired.Count == 0) break;

            var orphanResumes = expired
                .Where(c => c.CandidateSubmittedAt is null && !string.IsNullOrWhiteSpace(c.ResumeFileName))
                .Select(c => c.ResumeFileName)
                .ToList();
            if (orphanResumes.Count > 0) await filesContainer.DeleteFilesIfExists(orphanResumes);

            chatRepository.DeleteRange(expired);
            await chatRepository.SaveChangesAsync();
            deleted += expired.Count;
        }

        return deleted;
    }
}
