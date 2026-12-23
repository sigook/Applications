using Covenant.Infrastructure.Services;
using Covenant.Core.BL.Interfaces.Agencies;
using Covenant.Api.Validators.Requests;
using Covenant.Common.Configuration;
using Covenant.Common.Entities.Companies;
using Covenant.Common.Entities.Requests;
using Covenant.Common.Entities;
using Covenant.Common.Enums;
using Covenant.Common.Functionals;
using Covenant.Common.Interfaces;
using Covenant.Common.Models.Requests;
using Covenant.Common.Repositories.Agencies;
using Covenant.Common.Repositories.Companies;
using Covenant.Common.Repositories.Notifications;
using Covenant.Common.Repositories.Requests;
using Covenant.Common.Repositories.Workers;
using Covenant.Common.Repositories;
using Covenant.Common.Resources;
using Covenant.Core.BL.Adapters;
using Covenant.Core.BL.Interfaces.Requests;
using Covenant.Core.BL.Interfaces;
using Covenant.Core.BL.Services.Requests;
using Covenant.Core.BL.Services;
using Covenant.Tests.Utils;
using MediatR;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using System.Linq.Expressions;
using Xunit;

namespace Covenant.Tests.Requests;

public class CreateRequestServiceTest
{
    private readonly Mock<IWorkerRepository> _workerRepository;
    private readonly Mock<IRequestRepository> _requestRepository;
    private readonly Mock<ICompanyRepository> _companyRepository;
    private readonly Mock<ILocationRepository> locationRepository;
    private readonly Mock<ICurrentUserService> currentUserService;
    private readonly IRequestService _sut;
    private readonly Guid _agencyId = Guid.NewGuid();
    private readonly Guid _workerId = Guid.NewGuid();
    private readonly Guid _jobPositionRateId = Guid.NewGuid();
    private readonly CompanyProfile _companyProfile = new CompanyProfile { Company = new User(CvnEmail.Create("company@company.com").Value) };
    private readonly DateTime _now = new DateTime(2018, 01, 01);
    private readonly RequestCreateModel _model;

    public CreateRequestServiceTest()
    {
        _workerRepository = new Mock<IWorkerRepository>();
        _requestRepository = new Mock<IRequestRepository>();
        _companyRepository = new Mock<ICompanyRepository>();
        _companyRepository.Setup(cr => cr.GetJobPosition(It.IsAny<Guid>())).ReturnsAsync(new CompanyProfileJobPositionRate
        {
            Rate = 1,
            WorkerRate = 1,
        });
        locationRepository = new Mock<ILocationRepository>();
        locationRepository.Setup(l => l.GetLocationById(It.IsAny<Guid>())).ReturnsAsync(new Location
        {
            City = new City
            {
                Province = new Province
                {
                    Country = new Country
                    {
                        Code = "USA"
                    }
                }
            }
        });
        currentUserService = new Mock<ICurrentUserService>();
        _companyRepository.Setup(cr => cr.GetAgencyId(It.IsAny<Guid>())).ReturnsAsync(Guid.NewGuid());
        _companyRepository.Setup(cr => cr.PaysHolidays(It.IsAny<Guid>())).ReturnsAsync(true);
        var timeProvider = new FakeTimeProvider(new DateTimeOffset(_now, TimeSpan.Zero));
        _sut = new RequestService(
            _companyRepository.Object,
            Mock.Of<IAgencyService>(),
            locationRepository.Object,
            timeProvider,
            _requestRepository.Object,
            Mock.Of<IWorkerRepository>(),
            Mock.Of<INotificationDataRepository>(),
            currentUserService.Object,
            Mock.Of<IRazorViewToStringRenderer>(),
            Mock.Of<IEmailService>(),
            new RequestCreateModelValidator(),
            new RequestUpdateRequirementsModelValidator(),
            new RequestAdapter(),
            Mock.Of<IMediator>(),
            new RichTextSanitizer());
        _model = new RequestCreateModel
        {
            JobTitle = "Waiter",
            WorkersQuantity = 1,
            Description = "Description",
            DurationBreak = TimeSpan.FromMinutes(15),
            Incentive = 15,
            IncentiveDescription = "Some Description",
            Requirements = "Requirements",
            JobPositionRateId = _jobPositionRateId,
            LocationId = Guid.NewGuid(),
        };
    }

    [Fact]
    public async Task CreateRequestSuccessfully()
    {
        Result<Guid> result = await _sut.CreateRequest(_model);
        Assert.True(result);
        Assert.Empty(result.Errors);
        _requestRepository.Verify(r => r.Create(It.Is<Request>(e => e.Status == RequestStatus.Open)), Times.Once);
        _requestRepository.Verify(r => r.SaveChangesAsync(), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreateRequestKeepsHolidayIsPaid(bool holidayIsPaid)
    {
        _model.HolidayIsPaid = holidayIsPaid;
        Result<Guid> result = await _sut.CreateRequest(_model);
        Assert.True(result);
        _requestRepository.Verify(r => r.Create(It.Is<Request>(e => e.HolidayIsPaid == holidayIsPaid)), Times.Once);
    }

    [Fact]
    public async Task CreateRequestIsHolidayUnpaidWhenCompanyDoesNotPayHolidays()
    {
        _companyRepository.Setup(cr => cr.PaysHolidays(It.IsAny<Guid>())).ReturnsAsync(false);
        _model.HolidayIsPaid = true;
        Result<Guid> result = await _sut.CreateRequest(_model);
        Assert.True(result);
        _requestRepository.Verify(r => r.Create(It.Is<Request>(e => !e.HolidayIsPaid)), Times.Once);
    }

    [Fact]
    public void HolidayIsPaidDefaultsToTrue() => Assert.True(new RequestCreateModel().HolidayIsPaid);

    [Fact]
    public async Task CreateRequestWithComplianceItems()
    {
        _model.ComplianceItems =
        [
            new RequestComplianceItemModel { Name = "ID", IsMandatory = true, DocumentTarget = ComplianceDocumentTarget.Identification1 },
            new RequestComplianceItemModel { Name = "WP", IsMandatory = false, DocumentTarget = ComplianceDocumentTarget.OtherDocument }
        ];
        Result<Guid> result = await _sut.CreateRequest(_model);
        Assert.True(result);
        _requestRepository.Verify(r => r.CreateRange(It.Is<List<RequestComplianceItem>>(items =>
            items.Count == 2
            && items.Any(i => i.Name == "ID" && i.IsMandatory && i.DocumentTarget == ComplianceDocumentTarget.Identification1)
            && items.Any(i => i.Name == "WP" && !i.IsMandatory && i.DocumentTarget == ComplianceDocumentTarget.OtherDocument))), Times.Once);
    }

    [Fact]
    public async Task ErrorWhenComplianceItemHasNoName()
    {
        _model.ComplianceItems = [new RequestComplianceItemModel { Name = " ", IsMandatory = true }];
        Result<Guid> result = await _sut.CreateRequest(_model);
        Assert.False(result);
    }

    [Fact]
    public async Task ErrorWhenComplianceItemsAreDuplicated()
    {
        _model.ComplianceItems =
        [
            new RequestComplianceItemModel { Name = "ID", IsMandatory = true },
            new RequestComplianceItemModel { Name = "id", IsMandatory = false }
        ];
        Result<Guid> result = await _sut.CreateRequest(_model);
        Assert.False(result);
    }

    [Fact]
    public async Task CompanyCreateRequestIgnoresAgencyOnlyFields()
    {
        SetupCompanyProfile();
        _model.BillingTitle = "Billing";
        _model.JobCosting = "Costing";
        _model.InternalRequirements = "Internal";
        _model.SalesRepresentativeId = Guid.NewGuid();
        _model.UsesRunners = false;
        _model.PunchCardOptionEnabled = false;
        _model.ComplianceItems = [new RequestComplianceItemModel { Name = "ID", IsMandatory = true }];

        Result<Guid> result = await _sut.CompanyCreateRequest(_model);

        Assert.True(result);
        _requestRepository.Verify(r => r.Create(It.Is<Request>(e =>
            e.Status == RequestStatus.PendingReview
            && e.BillingTitle == _model.JobTitle
            && e.JobCosting == null
            && e.InternalRequirements == null
            && e.UsesRunners
            && e.PunchCardOptionEnabled)), Times.Once);
        _requestRepository.Verify(r => r.Create(It.IsAny<RequestComission>()), Times.Never);
        _requestRepository.Verify(r => r.CreateRange(It.Is<List<RequestComplianceItem>>(items => items.Count == 0)), Times.Once);
    }

    [Fact]
    public async Task CompanyUserCreatingRequestIsLinkedToIt()
    {
        SetupCompanyProfile();
        var userId = Guid.NewGuid();
        currentUserService.Setup(c => c.IsCompanyUser()).Returns(true);
        currentUserService.Setup(c => c.GetUserId()).Returns(userId);
        _model.CompanyUserIds = [Guid.NewGuid()];

        Result<Guid> result = await _sut.CompanyCreateRequest(_model);

        Assert.True(result);
        _requestRepository.Verify(r => r.Create(It.Is<RequestCompanyUser>(rcu => rcu.CompanyUserId == userId)), Times.Once);
        _requestRepository.Verify(r => r.Create(It.Is<RequestCompanyUser>(rcu => rcu.CompanyUserId != userId)), Times.Never);
    }

    [Fact]
    public async Task CompanyAdminCreatingRequestKeepsSelectedCompanyUsers()
    {
        SetupCompanyProfile();
        var selectedUserId = Guid.NewGuid();
        _model.CompanyUserIds = [selectedUserId];

        Result<Guid> result = await _sut.CompanyCreateRequest(_model);

        Assert.True(result);
        _requestRepository.Verify(r => r.Create(It.Is<RequestCompanyUser>(rcu => rcu.CompanyUserId == selectedUserId)), Times.Once);
    }

    [Fact]
    public async Task ErrorWhenIsAndInvalidJobPositionRate()
    {
        _companyRepository.Setup(cr => cr.GetJobPosition(It.IsAny<Guid>())).ReturnsAsync(default(CompanyProfileJobPositionRate));
        var request = FakeData.FakeRequest(_agencyId, _companyProfile.Company.Id, _jobPositionRateId);
        Result<Guid> result = await _sut.CreateRequest(_model);
        Assert.False(result);
        Assert.Equal(ApiResources.InvalidJobPosition, result.Errors.First().Message);
    }

    [Fact]
    public async Task WebsiteCreateRequestSubmitsItForReviewWithTheContactNote()
    {
        var companyUserId = Guid.NewGuid();
        _model.CompanyProfileId = Guid.NewGuid();
        _model.CompanyUserIds = [companyUserId];
        _model.InternalRequirements = "Internal";

        Result<Guid> result = await _sut.WebsiteCreateRequest(_model, "Created from the website chat");

        Assert.True(result);
        _requestRepository.Verify(r => r.Create(It.Is<Request>(e =>
            e.Status == RequestStatus.PendingReview
            && e.CreatedBy == RequestService.WebsiteChatCreatedBy
            && e.BillingTitle == _model.JobTitle
            && e.InternalRequirements == null)), Times.Once);
        _requestRepository.Verify(r => r.Create(It.Is<RequestCompanyUser>(rcu => rcu.CompanyUserId == companyUserId)), Times.Once);
        _requestRepository.Verify(r => r.Create(It.Is<RequestNote>(n => n.RequestId == result.Value)), Times.Once);
    }

    [Fact]
    public async Task WebsiteCreateRequestWithoutNoteFailsWithoutCreatingAnything()
    {
        Result<Guid> result = await _sut.WebsiteCreateRequest(_model, null);

        Assert.False(result);
        _requestRepository.Verify(r => r.Create(It.IsAny<Request>()), Times.Never);
    }

    private void SetupCompanyProfile()
    {
        _companyProfile.AgencyId = _agencyId;
        _companyRepository.Setup(cr => cr.GetCompanyProfile(It.IsAny<Expression<Func<CompanyProfile, bool>>>())).ReturnsAsync(_companyProfile);
    }
}
