using Covenant.Api.Validators.Chats;
using Covenant.Api.Validators.Website;
using Covenant.Common.Functionals;
using Covenant.Common.Models.Chats;
using Covenant.Common.Models.Locations;
using Covenant.Common.Models.Website;
using Covenant.Common.Repositories;
using Covenant.Common.Repositories.Requests;
using Covenant.Core.BL.Interfaces.Candidates;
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
            new CandidateViewModelValidator());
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

    [Theory]
    [InlineData("forklift", "toronto, on", new[] { "101" })]
    [InlineData(null, "Mississauga", new[] { "102" })]
    [InlineData("labour", null, new[] { "102" })]
    [InlineData(null, null, new[] { "101", "102" })]
    [InlineData("welder", "Toronto", new string[0])]
    public async Task SearchOpenJobs_FiltersByTitleAndCity(string jobTitle, string city, string[] expected)
    {
        var jobs = await _sut.SearchOpenJobs(jobTitle, city);

        Assert.Equal(expected, jobs.Select(j => j.NumberId));
    }

    [Fact]
    public async Task SearchOpenJobs_ReturnsAtMostTheMaximum()
    {
        SetupJobs([.. Enumerable.Range(1, 8).Select(i => Job(i.ToString(), "Packer", "Toronto Ontario"))]);

        var jobs = await _sut.SearchOpenJobs("packer", null);

        Assert.Equal(ChatCandidateService.MaxJobs, jobs.Count);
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
