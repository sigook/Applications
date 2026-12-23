using Covenant.Common.Entities.Companies;
using Covenant.Common.Functionals;
using Covenant.Common.Models.Chats;
using Covenant.Common.Models.Companies;
using Covenant.Common.Models.Locations;
using Covenant.Common.Models.Requests;
using Covenant.Common.Repositories.Companies;
using Covenant.Core.BL.Interfaces.Requests;
using Microsoft.Extensions.Time.Testing;
using Moq;
using System.Linq.Expressions;
using Xunit;
using Covenant.Core.BL.Services.Chats.Tools.Companies;

namespace Covenant.Tests.Chats.Tools.Companies;

public class ChatCompanyRequestServiceTest
{
    private static readonly Guid CompanyProfileId = Guid.NewGuid();
    private static readonly Guid CompanyUserId = Guid.NewGuid();
    private static readonly Guid RoleId = Guid.NewGuid();
    private static readonly Guid LocationId = Guid.NewGuid();
    private static readonly Guid RequestId = Guid.NewGuid();
    private static readonly Guid ConversationId = Guid.NewGuid();
    private readonly Mock<ICompanyRepository> _companyRepository = new();
    private readonly Mock<IRequestService> _requestService = new();
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 3, 10, 9, 0, 0, TimeSpan.Zero));
    private readonly ChatCompanyRequestService _sut;
    private RequestCreateModel _createdModel;
    private string _createdNote;

    public ChatCompanyRequestServiceTest()
    {
        _timeProvider.SetLocalTimeZone(TimeZoneInfo.Utc);
        _companyRepository.Setup(r => r.FindCompaniesByEmail(It.IsAny<string>())).ReturnsAsync([]);
        _companyRepository.Setup(r => r.FindCompaniesByEmailDomain(It.IsAny<string>())).ReturnsAsync([]);
        _companyRepository.Setup(r => r.FindCompaniesByName(It.IsAny<string>())).ReturnsAsync([]);
        SetupRoles("Forklift Operator");
        SetupLocations(Location(LocationId, "Toronto"));
        _requestService
            .Setup(s => s.WebsiteCreateRequest(It.IsAny<RequestCreateModel>(), It.IsAny<string>()))
            .Callback((RequestCreateModel model, string note) => { _createdModel = model; _createdNote = note; })
            .ReturnsAsync(Result.Ok(RequestId));
        _sut = new ChatCompanyRequestService(_companyRepository.Object, _requestService.Object, _timeProvider);
    }

    private static CompanyEmailMatchModel Match(Guid? companyProfileId = null, string name = "Acme Logistics", Guid? companyUserId = null) =>
        new() { CompanyProfileId = companyProfileId ?? CompanyProfileId, CompanyName = name, CompanyUserId = companyUserId };

    private static LocationDetailModel Location(Guid id, string city, string address = null, string postalCode = null) =>
        new() { Id = id, City = new CityModel { Value = city }, Address = address, PostalCode = postalCode };

    private void SetupLocationsPerCompany(LocationDetailModel[] first, LocationDetailModel[] second) =>
        _companyRepository
            .SetupSequence(r => r.GetCompanyLocations(It.IsAny<Expression<Func<CompanyProfileLocation, bool>>>()))
            .ReturnsAsync(first)
            .ReturnsAsync(second);

    private void SetupRoles(params string[] names) =>
        _companyRepository.Setup(r => r.GetJobPositions(CompanyProfileId)).ReturnsAsync(names
            .Select((name, index) => new CompanyProfileJobPositionRateModel { Id = index == 0 ? RoleId : Guid.NewGuid(), JobPosition = name })
            .ToList());

    private void SetupLocations(params LocationDetailModel[] locations) =>
        _companyRepository
            .Setup(r => r.GetCompanyLocations(It.IsAny<Expression<Func<CompanyProfileLocation, bool>>>()))
            .ReturnsAsync(locations);

    private void SetupExactMatch(params CompanyEmailMatchModel[] matches) =>
        _companyRepository.Setup(r => r.FindCompaniesByEmail("ana@acme.com")).ReturnsAsync([.. matches]);

    private static CompanyLeadModel Lead(string email = "Ana@Acme.com", string startDate = "2026-03-16", string position = "forklift operator", string city = "Toronto, ON", string companyName = "Acme", string workAddress = null) => new()
    {
        CompanyName = companyName,
        ContactName = "Ana Diaz",
        Email = email,
        Phone = "416 555 0100",
        Position = position,
        WorkersNeeded = 5,
        City = city,
        WorkAddress = workAddress,
        StartDate = startDate,
        Shift = "Mon-Fri 7am-3pm",
        Notes = "Steel toe boots"
    };

    [Fact]
    public async Task UnknownEmailAndDomain_ReturnsNoMatchWithoutCreatingARequest()
    {
        var result = await _sut.TryCreateRequest(Lead(), ConversationId);

        Assert.Equal(ChatCompanyRequestResult.NoMatch, result);
        _companyRepository.Verify(r => r.FindCompaniesByEmailDomain("acme.com"), Times.Once);
        _requestService.Verify(s => s.WebsiteCreateRequest(It.IsAny<RequestCreateModel>(), It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData("Acme", "Acme")]
    [InlineData("Acme Logistics Inc.", "Acme Logistics")]
    [InlineData("  Acme,  Ltd ", "Acme")]
    public async Task UnknownEmailWithSimilarCompanyName_CreatesTheRequestForThatClient(string typed, string searched)
    {
        _companyRepository.Setup(r => r.FindCompaniesByName(searched)).ReturnsAsync([Match()]);

        var result = await _sut.TryCreateRequest(Lead(companyName: typed), ConversationId);

        Assert.Equal(RequestId, result.RequestId);
        Assert.Equal(ChatCompanyRequestService.RecognizedByName, result.RecognizedBy);
        Assert.Equal(CompanyProfileId, _createdModel.CompanyProfileId);
        Assert.Null(_createdModel.CompanyUserIds);
        Assert.Contains("Client recognized by: company name only.", _createdNote);
    }

    [Fact]
    public async Task SimilarCompanyNameButUnknownRole_NamesThePossibleClientWithoutCreatingARequest()
    {
        _companyRepository.Setup(r => r.FindCompaniesByName("Acme")).ReturnsAsync([Match()]);

        var result = await _sut.TryCreateRequest(Lead(position: "welder"), ConversationId);

        Assert.Null(result.RequestId);
        Assert.Equal(["Acme Logistics"], result.MatchedCompanies);
        Assert.Equal(ChatCompanyRequestService.RoleNotMatched, result.Reason);
        Assert.Equal(ChatCompanyRequestService.RecognizedByName, result.RecognizedBy);
    }

    [Theory]
    [InlineData("AB")]
    [InlineData("Inc.")]
    [InlineData(null)]
    public async Task CompanyNameTooShortToSearch_ReturnsNoMatchWithoutSearching(string typed)
    {
        var result = await _sut.TryCreateRequest(Lead(companyName: typed), ConversationId);

        Assert.Equal(ChatCompanyRequestResult.NoMatch, result);
        _companyRepository.Verify(r => r.FindCompaniesByName(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task KnownEmail_NeverSearchesByName()
    {
        SetupExactMatch(Match());

        await _sut.TryCreateRequest(Lead(), ConversationId);

        _companyRepository.Verify(r => r.FindCompaniesByName(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task KnownCompanyUser_CreatesTheRequestLinkedToThatUser()
    {
        SetupExactMatch(Match(), Match(companyUserId: CompanyUserId));

        var result = await _sut.TryCreateRequest(Lead(), ConversationId);

        Assert.Equal(RequestId, result.RequestId);
        Assert.Equal(["Acme Logistics"], result.MatchedCompanies);
        Assert.Equal(CompanyProfileId, _createdModel.CompanyProfileId);
        Assert.Equal(RoleId, _createdModel.JobPositionRateId);
        Assert.Equal("Forklift Operator", _createdModel.JobTitle);
        Assert.Equal(LocationId, _createdModel.LocationId);
        Assert.Equal(5, _createdModel.WorkersQuantity);
        Assert.Equal(new DateTime(2026, 3, 16), _createdModel.StartAt);
        Assert.Equal("Mon-Fri 7am-3pm Steel toe boots", _createdModel.Description);
        Assert.Equal(ChatCompanyRequestService.ToBeConfirmed, _createdModel.Requirements);
        Assert.Equal([CompanyUserId], _createdModel.CompanyUserIds);
        Assert.Contains("Ana Diaz, Ana@Acme.com, 416 555 0100", _createdNote);
        Assert.Contains("Client recognized by: email address.", _createdNote);
        Assert.Contains(ConversationId.ToString(), _createdNote);
        _companyRepository.Verify(r => r.FindCompaniesByEmailDomain(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task KnownDomainOnly_CreatesTheRequestWithoutACompanyUser()
    {
        _companyRepository.Setup(r => r.FindCompaniesByEmailDomain("acme.com")).ReturnsAsync([Match(), Match()]);

        var result = await _sut.TryCreateRequest(Lead(), ConversationId);

        Assert.Equal(RequestId, result.RequestId);
        Assert.Equal(ChatCompanyRequestService.RecognizedByDomain, result.RecognizedBy);
        Assert.Null(_createdModel.CompanyUserIds);
    }

    [Theory]
    [InlineData("ana@gmail.com")]
    [InlineData("ana@Outlook.com")]
    public async Task PublicEmailDomain_IsNeverMatchedByDomain(string email)
    {
        var result = await _sut.TryCreateRequest(Lead(email), ConversationId);

        Assert.Equal(ChatCompanyRequestResult.NoMatch, result);
        _companyRepository.Verify(r => r.FindCompaniesByEmailDomain(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SeveralCompanies_OnlyOneInTheCity_CreatesTheRequestForThatOne()
    {
        SetupExactMatch(Match(Guid.NewGuid(), "Acme Foods"), Match());
        SetupLocationsPerCompany([Location(Guid.NewGuid(), "Ottawa")], [Location(LocationId, "Toronto")]);

        var result = await _sut.TryCreateRequest(Lead(), ConversationId);

        Assert.Equal(RequestId, result.RequestId);
        Assert.Equal(["Acme Logistics"], result.MatchedCompanies);
        Assert.Equal(CompanyProfileId, _createdModel.CompanyProfileId);
        Assert.Equal(LocationId, _createdModel.LocationId);
    }

    [Fact]
    public async Task SeveralCompaniesInTheSameCity_WithoutWorkAddress_AsksForIt()
    {
        SetupExactMatch(Match(Guid.NewGuid(), "Acme Foods"), Match());

        var result = await _sut.TryCreateRequest(Lead(), ConversationId);

        Assert.Equal(ChatCompanyRequestResult.AskWorkAddress, result);
        Assert.Empty(result.MatchedCompanies);
        _requestService.Verify(s => s.WebsiteCreateRequest(It.IsAny<RequestCreateModel>(), It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData("200 Front St W, Toronto m5v 3k2")]
    [InlineData("200 front st. w")]
    public async Task SeveralCompaniesInTheSameCity_WorkAddressOfOne_CreatesTheRequestForThatOne(string workAddress)
    {
        SetupExactMatch(Match(Guid.NewGuid(), "Acme Foods"), Match());
        SetupLocationsPerCompany(
            [Location(Guid.NewGuid(), "Toronto", "15 King St E", "M5C 1E9")],
            [Location(LocationId, "Toronto", "200 Front St W", "M5V 3K2")]);

        var result = await _sut.TryCreateRequest(Lead(workAddress: workAddress), ConversationId);

        Assert.Equal(RequestId, result.RequestId);
        Assert.Equal(CompanyProfileId, _createdModel.CompanyProfileId);
        Assert.Contains($"Work address as typed: {workAddress}.", _createdNote);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("1 Yonge St")]
    public async Task SeveralCompaniesInTheSameCity_WorkAddressOfNone_ReturnsTheirNamesWithoutCreatingARequest(string workAddress)
    {
        SetupExactMatch(Match(), Match(Guid.NewGuid(), "Acme Foods"));
        SetupLocationsPerCompany(
            [Location(LocationId, "Toronto", "200 Front St W", "M5V 3K2")],
            [Location(Guid.NewGuid(), "Toronto", "15 King St E", null)]);

        var result = await _sut.TryCreateRequest(Lead(workAddress: workAddress), ConversationId);

        Assert.Null(result.RequestId);
        Assert.Equal(["Acme Logistics", "Acme Foods"], result.MatchedCompanies);
        Assert.Equal(ChatCompanyRequestService.SeveralCompanies, result.Reason);
        Assert.Equal(ChatCompanyRequestService.RecognizedByEmail, result.RecognizedBy);
    }

    [Fact]
    public async Task SeveralLocationsInTheSameCity_UsesTheOneAtTheWorkAddress()
    {
        SetupExactMatch(Match());
        var front = Guid.NewGuid();
        SetupLocations(Location(LocationId, "Toronto", "15 King St E", "M5C 1E9"), Location(front, "Toronto", "200 Front St W", "M5V 3K2"));

        await _sut.TryCreateRequest(Lead(workAddress: "M5V3K2"), ConversationId);

        Assert.Equal(front, _createdModel.LocationId);
    }

    [Theory]
    [InlineData("next Monday")]
    [InlineData(null)]
    [InlineData("2026-03-09")]
    public async Task StartDateNotExactOrInThePast_DoesNotCreateARequest(string startDate)
    {
        SetupExactMatch(Match());

        var result = await _sut.TryCreateRequest(Lead(startDate: startDate), ConversationId);

        Assert.Null(result.RequestId);
        Assert.Equal(ChatCompanyRequestService.StartDateNotExact, result.Reason);
    }

    [Fact]
    public async Task PositionContainedInOneRole_UsesThatRole()
    {
        SetupExactMatch(Match());
        SetupRoles("Forklift Operator", "General Labour");

        var result = await _sut.TryCreateRequest(Lead(position: "forklift"), ConversationId);

        Assert.Equal(RequestId, result.RequestId);
        Assert.Equal(RoleId, _createdModel.JobPositionRateId);
    }

    [Fact]
    public async Task ExactRoleNameWinsOverPartialMatches()
    {
        SetupExactMatch(Match());
        SetupRoles("Forklift Operator", "Forklift Operator Night");

        var result = await _sut.TryCreateRequest(Lead(), ConversationId);

        Assert.Equal(RequestId, result.RequestId);
        Assert.Equal(RoleId, _createdModel.JobPositionRateId);
    }

    [Theory]
    [InlineData("welder")]
    [InlineData("operator")]
    public async Task PositionMatchingNoneOrSeveralRoles_DoesNotCreateARequest(string position)
    {
        SetupExactMatch(Match());
        SetupRoles("Forklift Operator", "Machine Operator");

        var result = await _sut.TryCreateRequest(Lead(position: position), ConversationId);

        Assert.Null(result.RequestId);
        Assert.Equal(ChatCompanyRequestService.RoleNotMatched, result.Reason);
    }

    [Fact]
    public async Task SeveralLocations_UsesTheOneInTheCityTheVisitorNamed()
    {
        SetupExactMatch(Match());
        var mississauga = Guid.NewGuid();
        SetupLocations(Location(LocationId, "Toronto"), Location(mississauga, "Mississauga"));

        await _sut.TryCreateRequest(Lead(city: "mississauga, on"), ConversationId);

        Assert.Equal(mississauga, _createdModel.LocationId);
    }

    [Theory]
    [InlineData("Ottawa")]
    [InlineData("Toronto")]
    public async Task CityMatchingNoneOrSeveralLocations_DoesNotCreateARequest(string city)
    {
        SetupExactMatch(Match());
        SetupLocations(Location(LocationId, "Toronto"), Location(Guid.NewGuid(), "Toronto"), Location(Guid.NewGuid(), null));

        var result = await _sut.TryCreateRequest(Lead(city: city), ConversationId);

        Assert.Null(result.RequestId);
        Assert.Equal(ChatCompanyRequestService.LocationNotMatched, result.Reason);
    }

    [Fact]
    public async Task RequestRejected_ReturnsTheErrorsAsTheReason()
    {
        SetupExactMatch(Match());
        _requestService
            .Setup(s => s.WebsiteCreateRequest(It.IsAny<RequestCreateModel>(), It.IsAny<string>()))
            .ReturnsAsync(Result.Fail<Guid>("Role has no rates"));

        var result = await _sut.TryCreateRequest(Lead(), ConversationId);

        Assert.Null(result.RequestId);
        Assert.Equal("Role has no rates", result.Reason);
        Assert.Equal(["Acme Logistics"], result.MatchedCompanies);
    }

    [Fact]
    public async Task WithoutShiftOrNotes_DescriptionSaysItIsToBeConfirmed()
    {
        SetupExactMatch(Match());
        var lead = Lead();
        lead.Shift = null;
        lead.Notes = " ";

        await _sut.TryCreateRequest(lead, ConversationId);

        Assert.Equal(ChatCompanyRequestService.ToBeConfirmed, _createdModel.Description);
    }
}
