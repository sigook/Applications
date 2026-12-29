using Covenant.Api.Authorization;
using Covenant.Api.Controllers.Agencies.Accounting;
using Covenant.Common.Configuration;
using Covenant.Common.Entities;
using Covenant.Common.Entities.Agencies;
using Covenant.Common.Entities.Companies;
using Covenant.Common.Entities.Requests;
using Covenant.Common.Entities.Workers;
using Covenant.Common.Interfaces;
using Covenant.Common.Interfaces.Storage;
using Covenant.Common.Models.Accounting;
using Covenant.Common.Models.Accounting.Invoices;
using Covenant.Common.Repositories.Accounting.Invoices;
using Covenant.Infrastructure.Contexts;
using Covenant.Infrastructure.Repositories.Accounting.Invoices;
using Covenant.Integration.Tests.Configuration;
using Covenant.Integration.Tests.Utils;
using Microsoft.EntityFrameworkCore;
using Moq;
using System.Net.Http.Json;
using Xunit;

namespace Covenant.Integration.Tests.Agencies.Accounting;

public class InvoicePayStubHoursConsistencyTest(SeededWebApplicationFactory<InvoicePayStubHoursConsistencyTest.Startup, InvoicePayStubHoursConsistencyTest.Data> factory) : BaseTestOrder, IClassFixture<SeededWebApplicationFactory<InvoicePayStubHoursConsistencyTest.Startup, InvoicePayStubHoursConsistencyTest.Data>>
{
    private readonly Data _data = factory.Data;
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task InvoiceAndPayStub_SplitTheSameHours_ForEveryTimeSheet()
    {
        var context = factory.Services.GetRequiredService<CovenantContext>();
        context.Holidays.Add(new Holiday(Data.HolidayDate, _data.CountryCode));
        await context.SaveChangesAsync();

        var invoice = await _client.PostAsJsonAsync(InvoicesController.RouteName, new CreateInvoiceModel { CompanyProfileId = _data.CompanyProfileId });
        invoice.EnsureSuccessStatusCode();
        var payStub = await _client.PostAsJsonAsync($"{PayStubsController.RouteName}/generate", new[] { _data.WorkerId });
        payStub.EnsureSuccessStatusCode();

        var billed = await context.Set<TimeSheetTotal>().AsNoTracking()
            .Where(t => _data.TimeSheetIds.Contains(t.TimeSheetId)).ToListAsync();
        var paid = await context.TimeSheetTotalPayrolls.AsNoTracking()
            .Where(t => _data.TimeSheetIds.Contains(t.TimeSheetId)).ToListAsync();

        var billedHours = billed.OrderBy(t => t.TimeSheetId).Select(ToHours).ToList();
        var paidHours = paid.OrderBy(t => t.TimeSheetId).Select(ToHours).ToList();
        Assert.Equal(_data.TimeSheetIds.Length, billedHours.Count);
        Assert.Equal(billedHours, paidHours);
        Assert.Equal(TimeSpan.FromHours(9.5), paidHours.Aggregate(TimeSpan.Zero, (sum, h) => sum + h.Holiday));
        Assert.Equal(TimeSpan.FromHours(4), paidHours.Aggregate(TimeSpan.Zero, (sum, h) => sum + h.Overtime));
        Assert.Equal(TimeSpan.FromHours(35), paidHours.Aggregate(TimeSpan.Zero, (sum, h) => sum + h.Regular));
    }

    [Fact]
    public async Task Invoice_BillsMissingHours_AtTheAgencyMissingRate_OrTheAgencyRateWhenEmpty()
    {
        var response = await _client.PostAsJsonAsync($"{InvoicesController.RouteName}/Preview", new CreateInvoiceModel { CompanyProfileId = _data.MissingCompanyProfileId });
        response.EnsureSuccessStatusCode();
        var preview = await response.Content.ReadFromJsonAsync<InvoicePreviewModel>();

        Assert.Equal(2 * 45m + 1 * Data.AgencyRate, preview.Items.Single(i => i.Description.EndsWith("/ Missing Hours")).Total);
        Assert.Equal(1 * 45m * Rates.DefaultRates.OverTime, preview.Items.Single(i => i.Description.EndsWith("/ Missing Overtime Hours")).Total);
    }

    private static Hours ToHours(ITimeSheetTotal total) =>
        new(total.TimeSheetId, total.RegularHours, total.OtherRegularHours, total.OvertimeHours, total.HolidayHours, total.TotalHours);

    private record Hours(Guid TimeSheetId, TimeSpan Regular, TimeSpan OtherRegular, TimeSpan Overtime, TimeSpan Holiday, TimeSpan Total);

    public class Startup
    {
        public void ConfigureServices(IServiceCollection services)
        {
            services.AddDefaultTestConfiguration();
            services.AddTestAuthenticationBuilder().AddTestAuth(o => o.AddAdminRole(Data.AgencyId));
            services.AddTestDatabase();
            services.AddSingleton<IInvoiceRepository, InvoiceRepositoryTest>();
            services.AddSingleton(Rates.DefaultRates);
            services.AddSingleton(TimeLimits.DefaultTimeLimits);
            services.AddSingleton<AgencyIdFilter>();
            services.AddSingleton(Mock.Of<IInvoicesContainer>());
            services.AddSingleton(Mock.Of<IPayStubsContainer>());
            var currentUserService = new Mock<ICurrentUserService>();
            currentUserService.Setup(s => s.GetAgencyId()).Returns(Data.AgencyId);
            currentUserService.Setup(s => s.GetAgencyIds()).Returns([Data.AgencyId]);
            currentUserService.Setup(s => s.GetUserId()).Returns(Data.CurrentUser.Id);
            services.AddSingleton(currentUserService.Object);
        }

        public void Configure(IApplicationBuilder app)
        {
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseResponseCaching();
            app.UseEndpoints(endpoints => endpoints.MapControllerRoute("default", "{controller}/{action=Index}/{id?}"));
        }

        private class InvoiceRepositoryTest(CovenantContext context) : InvoiceRepository(context)
        {
            public override Task<NextNumberModel> GetNextInvoiceNumber(Guid agencyId) => Task.FromResult(new NextNumberModel { NextNumber = 1 });
        }
    }

    public class Data : ITestData
    {
        public const decimal AgencyRate = 30m;
        public static readonly Guid AgencyId = Guid.NewGuid();
        public static readonly DateTime Sunday = new(2019, 03, 10);
        public static readonly DateTime HolidayDate = Sunday.AddDays(2);
        public static readonly User CurrentUser = FakeData.FakeUser();

        private readonly City city;
        private readonly CompanyProfile company;
        private readonly CompanyProfile missingCompany;
        private readonly Request missingRequest;
        private readonly TimeSheet[] missingTimeSheets;
        private readonly WorkerProfile worker;
        private readonly Request lowThreshold;
        private readonly Request highThreshold;
        private readonly TimeSheet[] timeSheets;

        public string CountryCode => city.Province.Country.Code;
        public Guid CompanyProfileId => company.Id;
        public Guid MissingCompanyProfileId => missingCompany.Id;
        public Guid WorkerId => worker.WorkerId;
        public Guid[] TimeSheetIds => [.. timeSheets.Select(t => t.Id)];

        public Data()
        {
            city = FakeData.FakeCity(FakeData.FakeProvince(FakeData.FakeCountry("CA")));
            var agency = FakeData.FakeAgency(AgencyId, city);
            company = FakeData.FakeCompanyProfile(agency, city: city, companyEmail: "consistency@company.ca");
            worker = FakeData.FakeWorkerProfile(agency, "consistency@worker.ca", city);
            lowThreshold = CreateRequest(company, overtimeStartsAfter: 15, breakIsPaid: false);
            highThreshold = CreateRequest(company, overtimeStartsAfter: 44, breakIsPaid: true);
            var lowBooking = WorkerRequest.AgencyBook(worker.Id, lowThreshold.Id);
            var highBooking = WorkerRequest.AgencyBook(worker.Id, highThreshold.Id);
            timeSheets =
            [
                Day(lowBooking, Sunday.AddDays(1)),
                Day(lowBooking, HolidayDate),
                Day(lowBooking, Sunday.AddDays(3)),
                Day(highBooking, Sunday.AddDays(4)),
                Day(highBooking, Sunday.AddDays(5))
            ];

            missingCompany = FakeData.FakeCompanyProfile(agency, city: city, companyEmail: "missing@company.ca");
            missingRequest = CreateRequest(missingCompany, overtimeStartsAfter: 44, breakIsPaid: true);
            var missingBooking = WorkerRequest.AgencyBook(worker.Id, missingRequest.Id);
            missingTimeSheets = [Day(missingBooking, Sunday.AddDays(8)), Day(missingBooking, Sunday.AddDays(9))];
            missingTimeSheets[0].UpdateMissing(TimeSpan.FromHours(2), TimeSpan.FromHours(1), 25, 45);
            missingTimeSheets[1].UpdateMissing(TimeSpan.FromHours(1), TimeSpan.Zero, 0, 0);
        }

        private Request CreateRequest(CompanyProfile companyProfile, int overtimeStartsAfter, bool breakIsPaid)
        {
            var rate = FakeData.FakeJobPositionRate(companyProfile, rate: AgencyRate, workerRate: 20);
            rate.UpdateOvertimeStartsAfter(TimeSpan.FromHours(overtimeStartsAfter));
            var request = new Request(companyProfile, rate);
            request.UpdateJobLocation(FakeData.FakeLocation(city), false);
            request.UpdateDurationBreak(TimeSpan.FromMinutes(30));
            request.UpdateBreakIsPaid(breakIsPaid);
            return request;
        }

        private static TimeSheet Day(WorkerRequest workerRequest, DateTime date) =>
            TimeSheet.CreateTimeSheet(workerRequest, date, TimeSpan.FromHours(10), now: Sunday).Value;

        public void Seed(CovenantContext context)
        {
            context.Cities.Add(city);
            context.Users.Add(CurrentUser);
            context.CompanyProfiles.AddRange(company, missingCompany);
            context.WorkerProfiles.Add(worker);
            context.Requests.AddRange(lowThreshold, highThreshold, missingRequest);
            context.TimeSheets.AddRange(timeSheets);
            context.TimeSheets.AddRange(missingTimeSheets);
            context.SaveChanges();
        }
    }
}
