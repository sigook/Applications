using Covenant.Common.Configuration;
using Covenant.Common.Entities.Candidates;
using Covenant.Common.Entities.Requests;
using Covenant.Common.Entities;
using Covenant.Common.Enums;
using Covenant.Common.Models.Candidates;
using Covenant.Infrastructure.Contexts;
using Covenant.Infrastructure.Repositories.Candidates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace Covenant.Tests.Candidates;

public class CandidateRepositoryTest
{
    private const string Skill = "General Labour";
    private readonly CandidateRepository _sut;
    private readonly CovenantContext _context;
    private readonly Guid _agencyId = Guid.NewGuid();
    private readonly Guid _requestId = Guid.NewGuid();
    private readonly Guid _cityId = Guid.NewGuid();

    public CandidateRepositoryTest()
    {
        var options = new DbContextOptionsBuilder<CovenantContext>()
            .UseInMemoryDatabase($"CandidateRepository_{Guid.NewGuid():N}").Options;
        _context = new CovenantContext(options);
        var filesOptions = new Mock<IOptions<FilesConfiguration>>();
        filesOptions.Setup(m => m.Value).Returns(new FilesConfiguration());
        _sut = new CandidateRepository(_context, filesOptions.Object);
    }

    private Candidate AddCandidate(string name, string email, string address, Guid? agencyId = null, bool dnu = false, string skill = Skill, Guid? cityId = null)
    {
        var candidate = new Candidate(agencyId ?? _agencyId, name) { Address = address, Dnu = dnu, CityId = cityId };
        if (email != null) candidate.AddEmail(CvnEmail.Create(email).Value);
        if (skill != null) candidate.AddSkill(skill);
        _context.Candidates.Add(candidate);
        return candidate;
    }

    private Task<List<CandidateContactInfoModel>> Invite() =>
        _sut.GetCandidatesAvailableToInvite(_agencyId, _requestId, [_cityId], [Skill]);

    [Fact]
    public async Task GetCandidatesAvailableToInviteFiltersIneligibleCandidates()
    {
        var eligible = AddCandidate("Eligible", "eligible@mail.com", "25 Bay St, Toronto ON");
        AddCandidate("Dnu", "dnu@mail.com", "25 Bay St, Toronto ON", dnu: true);
        AddCandidate("No Email", null, "25 Bay St, Toronto ON");
        AddCandidate("No Address", "noaddress@mail.com", null);
        AddCandidate("Other Agency", "otheragency@mail.com", "25 Bay St, Toronto ON", agencyId: Guid.NewGuid());
        AddCandidate("No Skill", "noskill@mail.com", "25 Bay St, Toronto ON", skill: null);
        AddCandidate("Other Skill", "otherskill@mail.com", "25 Bay St, Toronto ON", skill: "Welder");
        var applied = AddCandidate("Applied", "applied@mail.com", "25 Bay St, Toronto ON");
        _context.RequestApplicants.Add(RequestApplicant.CreateWithCandidate(_requestId, applied.Id, "Sigook", null, RequestApplicantStatus.Pending).Value);
        await _context.SaveChangesAsync();

        var result = await Invite();

        var single = Assert.Single(result);
        Assert.Equal(eligible.Id, single.Id);
        Assert.Equal(eligible.Name, single.Name);
        Assert.Equal(eligible.Email, single.Email);
        Assert.Equal(eligible.Address, single.Address);
        Assert.Equal([Skill], single.Skills);
    }

    [Fact]
    public async Task GetCandidatesAvailableToInviteKeepsCandidatesAppliedToOtherRequests()
    {
        var candidate = AddCandidate("Other Request", "otherrequest@mail.com", "25 Bay St, Toronto ON");
        _context.RequestApplicants.Add(RequestApplicant.CreateWithCandidate(Guid.NewGuid(), candidate.Id, "Sigook", null, RequestApplicantStatus.Pending).Value);
        await _context.SaveChangesAsync();

        var result = await Invite();

        Assert.Contains(result, c => c.Id == candidate.Id);
    }

    [Fact]
    public async Task GetCandidatesAvailableToInviteKeepsOnlyCandidatesOfTheGivenCities()
    {
        var inCity = AddCandidate("In City", "incity@mail.com", null, cityId: _cityId);
        AddCandidate("Other City", "othercity@mail.com", "25 Bay St, Toronto ON", cityId: Guid.NewGuid());
        await _context.SaveChangesAsync();

        var result = await Invite();

        Assert.Equal([inCity.Id], result.Select(c => c.Id));
    }

    [Fact]
    public async Task GetCandidatesAvailableToInviteMatchesSkillsContainedInTheJobTitle()
    {
        var candidate = AddCandidate("Forklift", "forklift@mail.com", "25 Bay St, Toronto ON", skill: "Forklift Operator");
        await _context.SaveChangesAsync();

        var result = await _sut.GetCandidatesAvailableToInvite(_agencyId, _requestId, [_cityId], ["Forklift Operator - Night"]);

        Assert.Equal(["Forklift Operator"], Assert.Single(result, c => c.Id == candidate.Id).Skills);
    }
}
