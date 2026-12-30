using Covenant.Common.Models.Website;
using Covenant.Common.Repositories.Requests;
using Covenant.Core.BL.Services.Requests;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using Xunit;

namespace Covenant.Tests.Requests;

public class JobSearchServiceTest
{
    private readonly Mock<IRequestRepository> _requestRepository = new();
    private readonly JobSearchService _sut;

    public JobSearchServiceTest()
    {
        _requestRepository.Setup(r => r.GetAvailableRequest(It.IsAny<IEnumerable<string>>())).ReturnsAsync(
        [
            Job("2506", "General Labor Night", "ROCKVILLE VIRGINIA", "VA"),
            Job("2554", "General Labour", "TORONTO ONTARIO", "ON"),
            Job("2600", "Packer", "VAUGHAN ONTARIO", "ON"),
            Job("2601", "Picker", "MIAMI FLORIDA", "FL")
        ]);
        _sut = new JobSearchService(_requestRepository.Object, new MemoryCache(new MemoryCacheOptions()));
    }

    private static JobViewModel Job(string number, string title, string location, string provinceCode) =>
        new() { NumberId = number, Title = title, Location = location, ProvinceCode = provinceCode };

    [Theory]
    [InlineData("general labor", null, new[] { "2506", "2554" })]
    [InlineData("general labour", null, new[] { "2554", "2506" })]
    [InlineData("genral labour", "virginia", new[] { "2506" })]
    [InlineData("picker", null, new[] { "2601", "2600" })]
    [InlineData(null, "VA", new[] { "2506" })]
    [InlineData(null, "Miami, FL", new[] { "2601" })]
    [InlineData(null, "Torotno", new[] { "2554" })]
    [InlineData("2600", null, new[] { "2600" })]
    [InlineData("welder", null, new string[0])]
    [InlineData(null, null, new[] { "2506", "2554", "2600", "2601" })]
    public async Task Search_ToleratesTyposAndListsExactTitlesFirst(string jobTitle, string location, string[] expected)
    {
        var jobs = await _sut.Search(new JobSearchModel { JobTitle = jobTitle, Location = location, Countries = ["USA", "CA"] });

        Assert.Equal(expected, jobs.Select(j => j.NumberId));
    }

    [Fact]
    public async Task Search_ByJobId_ReturnsOnlyThatJob()
    {
        var jobs = await _sut.Search(new JobSearchModel { JobId = "2554", Countries = ["CA"] });

        Assert.Equal("2554", Assert.Single(jobs).NumberId);
    }

    [Fact]
    public async Task Search_ReadsTheOpenJobsOncePerCountries()
    {
        await _sut.Search(new JobSearchModel { JobTitle = "packer", Countries = ["USA", "CA"] });
        await _sut.Search(new JobSearchModel { JobTitle = "picker", Countries = ["CA", "USA"] });
        await _sut.Search(new JobSearchModel { Countries = ["CA"] });

        _requestRepository.Verify(r => r.GetAvailableRequest(It.IsAny<IEnumerable<string>>()), Times.Exactly(2));
    }
}
