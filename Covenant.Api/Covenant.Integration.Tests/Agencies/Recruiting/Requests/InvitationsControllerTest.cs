using Covenant.Api.Authorization;
using Covenant.Api.Controllers.Agencies.Recruiting.Requests;
using Covenant.Common.Entities.Candidates;
using Covenant.Common.Entities.Notifications;
using Covenant.Common.Entities.Requests;
using Covenant.Common.Entities.Workers;
using Covenant.Common.Entities;
using Covenant.Common.Interfaces;
using Covenant.Common.Models.Requests.Agencies;
using Covenant.Common.Models.Requests;
using Covenant.Core.BL.Services.Requests;
using Covenant.Infrastructure.Contexts;
using Covenant.Integration.Tests.Configuration;
using Covenant.Integration.Tests.Utils;
using Moq;
using System.Net.Http.Json;
using System.Net;
using Xunit;

namespace Covenant.Integration.Tests.Agencies.Recruiting.Requests;

public class InvitationsControllerTest(CustomWebApplicationFactory<InvitationsControllerTest.Startup> factory) : IClassFixture<CustomWebApplicationFactory<InvitationsControllerTest.Startup>>
{
    private readonly CustomWebApplicationFactory<Startup> _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();

    private static string Uri(Guid requestId) => InvitationsController.RouteName.Replace("{requestId:guid}", requestId.ToString());

    private async Task<RequestInvitationPreviewModel> Preview(params Guid[] cityIds)
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync($"{Uri(Data.Request.Id)}/preview", new RequestInvitationModel { CityIds = [.. cityIds] });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RequestInvitationPreviewModel>();
    }

    [Fact]
    public async Task PreviewWithNearbyCitiesReturnsWorkersAndCandidatesWithAMatchingSkill()
    {
        RequestInvitationPreviewModel preview = await Preview(Data.Toronto.Id, Data.Mississauga.Id);

        Assert.Equal(Data.Request.NumberId, preview.NumberId);
        Assert.Equal("Toronto", preview.RequestCity);
        Assert.Equal(["Forklift Operator - Night", "General Labour"], preview.SkillTerms);
        Assert.Equal(["Mississauga", "Toronto"], preview.Cities);
        Assert.Equal(
            [(Data.TorontoForklift.WorkerId, "Toronto", "Forklift Operator"), (Data.MississaugaLabour.WorkerId, "Mississauga", "general labour")],
            preview.Workers.Select(w => (w.Id, w.City, Assert.Single(w.Skills))).OrderBy(w => w.City == "Mississauga"));
        Assert.Equal(
            [(Data.MississaugaCandidate.Id, "Mississauga"), (Data.AddressCandidate.Id, "Mississauga")],
            preview.Candidates.Select(c => (c.Id, c.City)).OrderBy(c => c.Id != Data.MississaugaCandidate.Id));
        Assert.True(preview.CanBeSent);
    }

    [Fact]
    public async Task PreviewWithoutCitiesUsesTheRequestCity()
    {
        RequestInvitationPreviewModel preview = await Preview();

        Assert.Equal(["Toronto"], preview.Cities);
        Assert.Equal([Data.TorontoForklift.WorkerId], preview.Workers.Select(w => w.Id));
        Assert.Empty(preview.Candidates);
    }

    [Fact]
    public async Task PreviewWithUnknownCityIsBadRequest()
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync($"{Uri(Data.Request.Id)}/preview", new RequestInvitationModel { CityIds = [Guid.NewGuid()] });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(RequestInvitationService.InvalidCitiesMessage, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PreviewOfUnknownRequestIsNotFound()
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync($"{Uri(Guid.NewGuid())}/preview", new RequestInvitationModel());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PostQueuesTheInvitationWithTheCities()
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync(Uri(Data.Request.Id), new RequestInvitationModel { CityIds = [Data.Toronto.Id, Data.Mississauga.Id] });

        response.EnsureSuccessStatusCode();
        var publisher = Mock.Get(_factory.Services.GetRequiredService<IMessagePublisher>());
        publisher.Verify(p => p.SendMessageAsync(
            It.Is<SendInvitationJob>(j => j.RequestId == Data.Request.Id && j.CityIds.Order().SequenceEqual(new[] { Data.Toronto.Id, Data.Mississauga.Id }.Order())),
            It.IsAny<string>(),
            It.IsAny<IReadOnlyDictionary<string, object>>()), Times.Once);
    }

    public class Startup
    {
        public void ConfigureServices(IServiceCollection services)
        {
            services.AddDefaultTestConfiguration();
            services.AddTestAuthenticationBuilder()
                .AddTestAuth(o =>
                {
                    o.AddAgencyPersonnelRole(Data.Request.CompanyProfile.AgencyId);
                    o.AddName("recruiter@test.com");
                });
            services.AddTestDatabase();
            services.AddSingleton<AgencyIdFilter>();
        }

        public void Configure(IApplicationBuilder app, CovenantContext context)
        {
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseEndpoints(endpoints => endpoints.MapControllerRoute(name: "default", pattern: "{controller}/{action=Index}/{id?}"));
            context.Cities.AddRange(Data.Toronto, Data.Mississauga, Data.Hamilton);
            context.Requests.Add(Data.Request);
            context.WorkerProfiles.AddRange(Data.TorontoForklift, Data.MississaugaLabour, Data.TorontoWelder, Data.HamiltonForklift);
            context.NotificationTypes.Add(NotificationType.NewRequestNotifyWorker);
            context.UserNotificationTypes.AddRange(new[] { Data.TorontoForklift, Data.MississaugaLabour, Data.TorontoWelder, Data.HamiltonForklift }
                .Select(w => new UserNotificationType(w.WorkerId, NotificationType.NewRequestNotifyWorker.Id) { EmailNotification = true }));
            context.Candidates.AddRange(Data.MississaugaCandidate, Data.AddressCandidate, Data.HamiltonCandidate, Data.TorontoWelderCandidate);
            context.SaveChanges();
        }
    }

    private static class Data
    {
        private static readonly Province Ontario = FakeData.FakeProvince();
        public static readonly City Toronto = new() { Value = "Toronto", Province = Ontario };
        public static readonly City Mississauga = new() { Value = "Mississauga", Province = Ontario };
        public static readonly City Hamilton = new() { Value = "Hamilton", Province = Ontario };

        public static readonly Request Request = FakeData.FakeRequest(location: FakeData.FakeLocation(Toronto))
            .With(r => r.UpdateJobTitle("Forklift Operator - Night"));
        private static readonly Guid AgencyId = Request.CompanyProfile.AgencyId;

        public static readonly WorkerProfile TorontoForklift = Worker(Toronto, "Forklift Operator");
        public static readonly WorkerProfile MississaugaLabour = Worker(Mississauga, "general labour");
        public static readonly WorkerProfile TorontoWelder = Worker(Toronto, "Welder");
        public static readonly WorkerProfile HamiltonForklift = Worker(Hamilton, "Forklift Operator");

        public static readonly Candidate MississaugaCandidate = Candidate("Forklift Operator", Mississauga.Id);
        public static readonly Candidate AddressCandidate = Candidate("General Labour", address: "1 Hurontario St, Mississauga ON");
        public static readonly Candidate HamiltonCandidate = Candidate("Forklift Operator", Hamilton.Id);
        public static readonly Candidate TorontoWelderCandidate = Candidate("Welder", Toronto.Id);

        private static WorkerProfile Worker(City city, string skill)
        {
            var worker = new WorkerProfile(FakeData.FakeUser(), AgencyId) { Location = FakeData.FakeLocation(city), FirstName = "Will", LastName = city.Value };
            worker.Skills.Add(new WorkerProfileSkill { Skill = skill, WorkerProfile = worker });
            return worker;
        }

        private static Candidate Candidate(string skill, Guid? cityId = null, string address = null)
        {
            var candidate = new Candidate(AgencyId, $"Cara {skill}") { CityId = cityId, Address = address };
            candidate.AddEmail(CvnEmail.Create($"cara.{Guid.NewGuid():N}@test.com").Value);
            candidate.AddSkill(skill);
            return candidate;
        }
    }
}
