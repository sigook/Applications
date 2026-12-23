using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using Covenant.Common.Models.Website;
using Moq;
using Xunit;
using Covenant.Core.BL.Interfaces.Chats.Tools.Candidates;
using Covenant.Core.BL.Services.Chats.Tools.Candidates;

namespace Covenant.Tests.Chats.Tools.Candidates;

public class SearchOpenJobsToolTest
{
    private readonly Mock<IChatCandidateService> _candidateService = new();
    private readonly ChatConversation _conversation = ChatConversation.Start(ChatSite.Covenant, DateTime.Now);
    private readonly SearchOpenJobsTool _sut;

    public SearchOpenJobsToolTest() => _sut = new SearchOpenJobsTool(_candidateService.Object);

    [Fact]
    public void Definition_HasNoRequiredFields()
    {
        Assert.Equal(SearchOpenJobsTool.Name, _sut.Definition.Name);
        Assert.DoesNotContain(_sut.Definition.Parameters, p => p.Required);
        Assert.Equal(SearchOpenJobsTool.JobsNotAvailable, _sut.FailureMessage);
    }

    [Fact]
    public async Task Execute_ListsTheJobsWithTheirNumbers()
    {
        _candidateService.Setup(s => s.SearchOpenJobs("forklift", "Toronto")).ReturnsAsync(
        [
            new JobViewModel { NumberId = "101", Title = "Forklift Operator", Location = "Toronto Ontario", Type = "Full Time", Shift = "", Salary = "$21.00" },
            new JobViewModel { NumberId = "102", Title = "Reach Truck", Location = "Toronto Ontario" }
        ]);

        var result = await _sut.Execute(_conversation, ChatToolInput.From(new { job_title = "forklift", city = "Toronto" }));

        Assert.False(result.IsError);
        Assert.Equal(
            $"{SearchOpenJobsTool.OpenJobsFound}\nJob number 101 | Forklift Operator | Toronto Ontario | Full Time | $21.00\nJob number 102 | Reach Truck | Toronto Ontario",
            result.Content);
    }

    [Fact]
    public async Task Execute_WithoutMatches_SaysSo()
    {
        _candidateService.Setup(s => s.SearchOpenJobs(null, null)).ReturnsAsync([]);

        var result = await _sut.Execute(_conversation, ChatToolInput.From(new { }));

        Assert.False(result.IsError);
        Assert.Equal(SearchOpenJobsTool.NoOpenJobs, result.Content);
    }
}
