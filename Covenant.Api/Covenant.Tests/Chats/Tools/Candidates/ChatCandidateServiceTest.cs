using Covenant.Api.Validators.Chats;
using Covenant.Api.Validators.Website;
using Covenant.Common.Configuration;
using Covenant.Common.Functionals;
using Covenant.Common.Models.Chats;
using Covenant.Common.Models.Locations;
using Covenant.Common.Models.Website;
using Covenant.Common.Repositories;
using Covenant.Common.Repositories.Requests;
using Covenant.Core.BL.Interfaces.Candidates;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using Covenant.Core.BL.Services.Chats.Tools.Candidates;

namespace Covenant.Tests.Chats.Tools.Candidates;

public class ChatCandidateServiceTest
{
    private static readonly Guid CityId = Guid.NewGuid();
    private static readonly Guid RequestId = Guid.NewGuid();
    private readonly Mock<IRequestRepository> _requestRepository = new();
    private readonly Mock<ICatalogRepository> _catalogRepository = new();
    private readonly Mock<ICandidateApplicationService> _applicationService = new();
    private readonly ChatCandidateService _sut;
    private CandidateViewModel _submitted;

    public ChatCandidateServiceTest()
    {
        SetupJobs(Job("101", "Forklift Operator", "Toronto Ontario", RequestId), Job("102", "General Labour", "Mississauga Ontario"));
        _catalogRepository.Setup(c => c.GetCity("Toronto")).ReturnsAsync(new CityModel(CityId, "Toronto"));
        _applicationService
            .Setup(s => s.SubmitStoredApplication(It.IsAny<CandidateViewModel>()))
            .Callback((CandidateViewModel candidate) => _submitted = candidate)
            .ReturnsAsync(Result.Ok());
        _sut = new ChatCandidateService(
            _requestRepository.Object,
            _catalogRepository.Object,
            _applicationService.Object,
            new ChatCandidateModelValidator(),
            new CandidateViewModelValidator(),
            Options.Create(new ChatConfiguration { MaxSearchJobs = 3 }));
    }

    private static JobViewModel Job(string number, string title, string location, Guid? requestId = null) =>
        new() { NumberId = number, Title = title, Location = location, RequestId = requestId ?? Guid.NewGuid() };

    private void SetupJobs(params JobViewModel[] jobs) =>
        _requestRepository.Setup(r => r.GetAvailableRequest(It.Is<IEnumerable<string>>(c => c.SequenceEqual(new[] { "CA", "USA" })))).ReturnsAsync(jobs);

    private static ChatCandidateModel Candidate(string email = "luis@mail.com", string city = "Toronto, ON", string phone = "+1 (416) 555-0100", string jobNumber = null, string skills = "Forklift, general labour, forklift, a skill that is far too long to be stored") => new()
    {
        FullName = " Luis Mora ",
        Email = email,
        City = city,
        Phone = phone,
        Skills = skills,
        HasVehicle = true,
        JobNumber = jobNumber
    };

    private static JobViewModel ProvinceJob(string number, string title, string province, string code, int day = 1) =>
        new() { NumberId = number, Title = title, Province = province, ProvinceCode = code, CreatedAt = new DateTime(2026, 1, day) };

    [Theory]
    [InlineData("Virginia")]
    [InlineData("virginia ")]
    [InlineData("VA")]
    public async Task SearchOpenJobs_ReturnsEveryJobOfTheProvinceWithTheClosestTitlesFirst(string province)
    {
        SetupJobs(
            ProvinceJob("1", "Warehouse Supervisor", "VIRGINIA", "VA", 3),
            ProvinceJob("2", "General Labor Night", "VIRGINIA", "VA", 1),
            ProvinceJob("3", "General Labour Day", "VIRGINIA", "VA", 1),
            ProvinceJob("4", "General Labour", "WEST VIRGINIA", "WV", 2));

        var result = await _sut.SearchOpenJobs(province, "general labour");

        Assert.Equal(["3", "2", "1"], result.Jobs.Select(j => j.NumberId));
        Assert.Equal(3, result.Total);
        Assert.Empty(result.OpenByProvince);
    }

    [Fact]
    public async Task SearchOpenJobs_ReturnsAtMostTheMaximumAndTheTotal()
    {
        SetupJobs([.. Enumerable.Range(1, 8).Select(i => ProvinceJob(i.ToString(), "Packer", "ONTARIO", "ON", i))]);

        var result = await _sut.SearchOpenJobs("Ontario", null);

        Assert.Equal(["8", "7", "6"], result.Jobs.Select(j => j.NumberId));
        Assert.Equal(8, result.Total);
    }

    [Theory]
    [InlineData("Texas")]
    [InlineData(null)]
    public async Task SearchOpenJobs_WithoutJobsInTheProvince_ReturnsTheCountByProvince(string province)
    {
        SetupJobs(
            ProvinceJob("1", "Packer", "VIRGINIA", "VA"),
            ProvinceJob("2", "Packer", "ONTARIO", "ON"),
            ProvinceJob("3", "Packer", "ONTARIO", "ON"));

        var result = await _sut.SearchOpenJobs(province, "packer");

        Assert.Empty(result.Jobs);
        Assert.Equal([new ChatProvinceJobs("ONTARIO", 2), new ChatProvinceJobs("VIRGINIA", 1)], result.OpenByProvince);
    }

    [Fact]
    public async Task Submit_SendsTheCandidateWithTheResolvedCityFormattedPhoneAndStoredResume()
    {
        var result = await _sut.Submit(Candidate(), "resume.pdf");

        Assert.True(result);
        Assert.Equal("Luis Mora", _submitted.FullName);
        Assert.Equal("luis@mail.com", _submitted.Email);
        Assert.Equal("416 555-0100", _submitted.Phone);
        Assert.Equal(CityId, _submitted.CityId);
        Assert.Equal(["Forklift", "general labour"], _submitted.Skills);
        Assert.True(_submitted.HasVehicle);
        Assert.Null(_submitted.RequestId);
        Assert.Equal("resume.pdf", _submitted.FileName);
    }

    [Theory]
    [InlineData("101")]
    [InlineData(" #101 ")]
    public async Task Submit_WithAnOpenJobNumber_AppliesToThatRequest(string jobNumber)
    {
        var result = await _sut.Submit(Candidate(jobNumber: jobNumber), null);

        Assert.True(result);
        Assert.Equal(RequestId, _submitted.RequestId);
    }

    [Fact]
    public async Task Submit_WithoutPhoneOrSkills_StillSends()
    {
        var result = await _sut.Submit(Candidate(phone: null, skills: null), null);

        Assert.True(result);
        Assert.Null(_submitted.Phone);
        Assert.Empty(_submitted.Skills);
    }

    [Theory]
    [InlineData("not-an-email", "Toronto", "4165550100", null, "Email")]
    [InlineData("luis@mail.com", "Atlantis", "4165550100", null, ChatCandidateService.CityNotFound)]
    [InlineData("luis@mail.com", "Toronto", "555-0100", null, ChatCandidateService.PhoneNotValid)]
    [InlineData("luis@mail.com", "Toronto", "4165550100", "999", ChatCandidateService.JobNotOpen)]
    public async Task Submit_WithAValueThatIsNotValid_FailsWithoutSending(string email, string city, string phone, string jobNumber, string expectedError)
    {
        var result = await _sut.Submit(Candidate(email, city, phone, jobNumber), null);

        Assert.False(result);
        Assert.Contains(expectedError, string.Join(" ", result.Errors.Select(e => e.Message)));
        _applicationService.Verify(s => s.SubmitStoredApplication(It.IsAny<CandidateViewModel>()), Times.Never);
    }
}
