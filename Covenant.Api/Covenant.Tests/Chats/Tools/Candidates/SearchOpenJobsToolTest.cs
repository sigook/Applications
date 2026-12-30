using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using Covenant.Common.Models.Chats;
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
    public void Definition_RequiresOnlyTheProvince()
    {
        Assert.Equal(SearchOpenJobsTool.Name, _sut.Definition.Name);
        Assert.Equal("province", Assert.Single(_sut.Definition.Parameters, p => p.Required).Name);
        Assert.Equal(SearchOpenJobsTool.JobsNotAvailable, _sut.FailureMessage);
    }

    [Theory]
    [InlineData(2, "")]
    [InlineData(9, "\nOnly 2 of the 9 open positions there are listed, closest titles first. If none fits, search again with another job title before saying there is nothing.")]
    public async Task Execute_ListsTheJobsWithTheirNumbers(int total, string note)
    {
        _candidateService.Setup(s => s.SearchOpenJobs("Ontario", "forklift")).ReturnsAsync(new ChatJobSearchResult(
        [
            new JobViewModel { NumberId = "101", Title = "Forklift Operator", Location = "Toronto Ontario", Type = "Full Time", Shift = "", Salary = "$21.00" },
            new JobViewModel { NumberId = "102", Title = "Reach Truck", Location = "Toronto Ontario" }
        ], total, []));

        var result = await _sut.Execute(_conversation, ChatToolInput.From(new { province = "Ontario", job_title = "forklift" }));

        Assert.False(result.IsError);
        Assert.Equal(
            $"{SearchOpenJobsTool.OpenJobsFound}\nJob number 101 | Forklift Operator | Toronto Ontario | Full Time | $21.00\nJob number 102 | Reach Truck | Toronto Ontario{note}",
            result.Content);
    }

    [Fact]
    public async Task Execute_WithoutJobsInTheProvince_ListsWhereThereAre()
    {
        _candidateService.Setup(s => s.SearchOpenJobs("Texas", null)).ReturnsAsync(new ChatJobSearchResult([], 0, [new("ONTARIO", 2), new("VIRGINIA", 1)]));

        var result = await _sut.Execute(_conversation, ChatToolInput.From(new { province = "Texas" }));

        Assert.False(result.IsError);
        Assert.Equal($"{SearchOpenJobsTool.NoOpenJobsInProvince}\nONTARIO: 2\nVIRGINIA: 1", result.Content);
    }

    [Fact]
    public async Task Execute_WithoutAnyOpenJob_SaysSo()
    {
        _candidateService.Setup(s => s.SearchOpenJobs("Texas", null)).ReturnsAsync(new ChatJobSearchResult([], 0, []));

        var result = await _sut.Execute(_conversation, ChatToolInput.From(new { province = "Texas" }));

        Assert.False(result.IsError);
        Assert.Equal(SearchOpenJobsTool.NoOpenJobs, result.Content);
    }
}
