using Covenant.Common.Configuration;
using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using Covenant.Common.Interfaces.Storage;
using Covenant.Common.Repositories.Chats;
using Covenant.Core.BL.Services.Chats;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

namespace Covenant.Tests.Chats;

public class ChatRetentionServiceTest
{
    private readonly Mock<IChatRepository> _chatRepository = new();
    private readonly Mock<IFilesContainer> _filesContainer = new();
    private readonly FakeTimeProvider _timeProvider = new();
    private readonly ChatConfiguration _configuration = new() { RetentionDaysWithoutOutcome = 30, RetentionDaysWithOutcome = 90 };
    private readonly ChatRetentionService _sut;

    public ChatRetentionServiceTest()
    {
        _sut = new ChatRetentionService(_chatRepository.Object, _filesContainer.Object, Options.Create(_configuration), _timeProvider);
    }

    private DateTime Now => _timeProvider.GetLocalNow().DateTime;

    private ChatConversation Conversation() => ChatConversation.Start(ChatSite.Covenant, Now);

    private void ExpiredBatches(params List<ChatConversation>[] batches)
    {
        var sequence = _chatRepository.SetupSequence(r => r.GetExpiredConversations(It.IsAny<DateTime>(), It.IsAny<DateTime>(), ChatRetentionService.BatchSize));
        foreach (var batch in batches) sequence = sequence.ReturnsAsync(batch);
        sequence.ReturnsAsync([]);
    }

    [Fact]
    public async Task UsesTheConfiguredRetentionPeriods()
    {
        ExpiredBatches();

        var deleted = await _sut.DeleteExpiredConversations();

        Assert.Equal(0, deleted);
        _chatRepository.Verify(r => r.GetExpiredConversations(Now.AddDays(-30), Now.AddDays(-90), ChatRetentionService.BatchSize), Times.Once);
        _chatRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }

    [Fact]
    public async Task DeletesEveryBatchUntilNoneIsLeft()
    {
        var first = new List<ChatConversation> { Conversation(), Conversation() };
        var second = new List<ChatConversation> { Conversation() };
        ExpiredBatches(first, second);

        var deleted = await _sut.DeleteExpiredConversations();

        Assert.Equal(3, deleted);
        _chatRepository.Verify(r => r.DeleteRange(first), Times.Once);
        _chatRepository.Verify(r => r.DeleteRange(second), Times.Once);
        _chatRepository.Verify(r => r.SaveChangesAsync(), Times.Exactly(2));
    }

    [Fact]
    public async Task DeletesOnlyTheResumesThatNeverBecameAnApplication()
    {
        var abandoned = Conversation();
        abandoned.AttachResume("abandoned.pdf", null, Now);
        var applied = Conversation();
        applied.AttachResume("applied.pdf", null, Now);
        applied.MarkCandidateSubmitted(Now);
        IEnumerable<string> removed = null;
        _filesContainer
            .Setup(f => f.DeleteFilesIfExists(It.IsAny<IEnumerable<string>>()))
            .Callback((IEnumerable<string> names) => removed = names)
            .Returns(Task.CompletedTask);
        ExpiredBatches([abandoned, applied, Conversation()]);

        await _sut.DeleteExpiredConversations();

        Assert.Equal(["abandoned.pdf"], removed);
    }

    [Fact]
    public async Task WithoutOrphanResumes_DoesNotTouchTheStorage()
    {
        ExpiredBatches([Conversation()]);

        await _sut.DeleteExpiredConversations();

        _filesContainer.Verify(f => f.DeleteFilesIfExists(It.IsAny<IEnumerable<string>>()), Times.Never);
    }

    [Fact]
    public async Task StopsAfterTheMaximumNumberOfBatches()
    {
        _chatRepository
            .Setup(r => r.GetExpiredConversations(It.IsAny<DateTime>(), It.IsAny<DateTime>(), ChatRetentionService.BatchSize))
            .ReturnsAsync(() => [Conversation()]);

        var deleted = await _sut.DeleteExpiredConversations();

        Assert.Equal(ChatRetentionService.MaxBatches, deleted);
    }
}
