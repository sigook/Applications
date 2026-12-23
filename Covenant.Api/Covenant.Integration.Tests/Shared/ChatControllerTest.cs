using Covenant.Api.Controllers.Shared;
using Covenant.Common.Configuration;
using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using Covenant.Common.Functionals;
using Covenant.Common.Interfaces;
using Covenant.Common.Interfaces.Storage;
using Covenant.Common.Models.Notifications;
using Covenant.Common.Models.Chats;
using Covenant.Common.Models.Website;
using Covenant.Core.BL.Services.Chats.Prompts;
using Covenant.Infrastructure.Contexts;
using Covenant.Integration.Tests.Utils;
using Covenant.Integration.Tests.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using System.Net;
using System.Net.Http.Json;
using System.Net.Mime;
using System.Text.Json;
using Xunit;
using Covenant.Core.BL.Services.Chats.Tools.Candidates;

namespace Covenant.Integration.Tests.Shared;

public class ChatControllerTest(CustomWebApplicationFactory<ChatControllerTest.Startup> factory) : IClassFixture<CustomWebApplicationFactory<ChatControllerTest.Startup>>
{
    private const int MaxUserMessages = 2;
    private readonly HttpClient _client = factory.CreateClient();

    private static string MessagesUrl(Guid conversationId) => $"{ChatController.RouteName}/{conversationId}/messages";

    private static string ResumeUrl(Guid conversationId) => $"{ChatController.RouteName}/{conversationId}/resume";

    private static MultipartFormDataContent ResumeFile(string fileName) =>
        new() { { new ByteArrayContent([1, 2, 3]), "file", fileName } };

    private async Task<Guid> SeedConversation(int userMessages = 0)
    {
        var now = new DateTime(2026, 1, 1, 10, 0, 0);
        var conversation = ChatConversation.Start(ChatSite.Covenant, now);
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<CovenantContext>();
        context.ChatConversations.Add(conversation);
        for (var i = 0; i < userMessages; i++)
        {
            context.ChatMessages.Add(conversation.AddMessage(ChatRole.User, $"Message {i}", now.AddMinutes(i)));
        }
        await context.SaveChangesAsync();
        return conversation.Id;
    }

    private Task<List<ChatMessage>> StoredMessages(Guid conversationId)
    {
        var context = factory.Services.GetRequiredService<CovenantContext>();
        return context.ChatMessages.AsNoTracking()
            .Where(m => m.ChatConversationId == conversationId)
            .OrderBy(m => m.CreatedAt)
            .ToListAsync();
    }

    private static List<ChatStreamEvent> ParseEvents(string body) =>
        body.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonSerializer.Deserialize<ChatStreamEvent>(line["data: ".Length..], JsonSerializerOptions.Web))
            .ToList();

    [Fact]
    public async Task SendMessage_StreamsTheReplyAsServerSentEventsAndStoresTheConversation()
    {
        var conversationId = await SeedConversation();

        var response = await _client.PostAsJsonAsync(MessagesUrl(conversationId), new SendChatMessageModel { Message = "I need 5 forklift operators" });

        response.EnsureSuccessStatusCode();
        Assert.Equal(MediaTypeNames.Text.EventStream, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            [ChatStreamEvent.Delta("Sure,"), ChatStreamEvent.Delta(" in which city?"), ChatStreamEvent.Done()],
            ParseEvents(await response.Content.ReadAsStringAsync()));
        Assert.Collection(
            await StoredMessages(conversationId),
            m => { Assert.Equal(ChatRole.User, m.Role); Assert.Equal("I need 5 forklift operators", m.Content); },
            m => { Assert.Equal(ChatRole.Assistant, m.Role); Assert.Equal("Sure, in which city?", m.Content); });
    }

    [Fact]
    public async Task SendMessage_UnknownConversation_ReturnsNotFound()
    {
        var response = await _client.PostAsJsonAsync(MessagesUrl(Guid.NewGuid()), new SendChatMessageModel { Message = "Hi" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task SendMessage_EmptyMessage_ReturnsBadRequestWithoutStoringIt()
    {
        var conversationId = await SeedConversation();

        var response = await _client.PostAsJsonAsync(MessagesUrl(conversationId), new SendChatMessageModel { Message = " " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await StoredMessages(conversationId));
    }

    [Fact]
    public async Task SendMessage_OverTheConversationLimit_ReturnsBadRequestWithoutStoringIt()
    {
        var conversationId = await SeedConversation(MaxUserMessages);

        var response = await _client.PostAsJsonAsync(MessagesUrl(conversationId), new SendChatMessageModel { Message = "One more" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(MaxUserMessages, (await StoredMessages(conversationId)).Count);
    }

    [Fact]
    public async Task SendMessage_WhenTheModelSubmitsTheLead_EmailsTheTeamOnceAndMarksTheConversation()
    {
        Startup.EmailService.Invocations.Clear();
        var conversationId = await SeedConversation();

        var response = await _client.PostAsJsonAsync(MessagesUrl(conversationId), new SendChatMessageModel { Message = FakeChatModelClient.ConfirmLead });

        response.EnsureSuccessStatusCode();
        Assert.Equal(
            [ChatStreamEvent.Delta("Sent: True"), ChatStreamEvent.Done()],
            ParseEvents(await response.Content.ReadAsStringAsync()));
        Startup.EmailService.Verify(
            e => e.SendEmail(It.Is<EmailParams>(p => p.Subject == "Staffing request from Acme Logistics" && p.EmailSettingName == EmailSettingName.CovenantNotification)),
            Times.Once);
        var context = factory.Services.GetRequiredService<CovenantContext>();
        var submittedAt = await context.ChatConversations.AsNoTracking().Where(c => c.Id == conversationId).Select(c => c.CompanyLeadSubmittedAt).SingleAsync();
        Assert.NotNull(submittedAt);
    }

    [Fact]
    public async Task SendMessage_WhenTheEmailDomainBelongsToAClient_CreatesTheRequestForReviewInsteadOfTheLeadEmail()
    {
        Startup.EmailService.Invocations.Clear();
        var company = FakeData.FakeCompanyProfile(fullName: "Client Corp", companyEmail: "owner@clientcorp.test");
        company.Active = true;
        company.Agency.AgencyType = AgencyType.Master;
        var role = FakeData.FakeJobPositionRate(company, "Forklift Operator");
        using (var scope = factory.Services.CreateScope())
        {
            var seed = scope.ServiceProvider.GetRequiredService<CovenantContext>();
            seed.CompanyProfiles.Add(company);
            seed.CompanyProfileJobPositionRates.Add(role);
            await seed.SaveChangesAsync();
        }
        var conversationId = await SeedConversation();

        var response = await _client.PostAsJsonAsync(MessagesUrl(conversationId), new SendChatMessageModel { Message = $"{FakeChatModelClient.ConfirmLead} New.Person@ClientCorp.test" });

        response.EnsureSuccessStatusCode();
        Assert.Equal(
            [ChatStreamEvent.Delta("Sent: True"), ChatStreamEvent.Done()],
            ParseEvents(await response.Content.ReadAsStringAsync()));
        var context = factory.Services.GetRequiredService<CovenantContext>();
        var requestId = await context.ChatConversations.AsNoTracking().Where(c => c.Id == conversationId).Select(c => c.RequestId).SingleAsync();
        Assert.NotNull(requestId);
        var request = await context.Requests.AsNoTracking().SingleAsync(r => r.Id == requestId);
        Assert.Equal(company.Id, request.CompanyProfileId);
        Assert.Equal(RequestStatus.PendingReview, request.Status);
        Assert.Equal(role.Id, request.JobPositionRateId);
        Assert.Equal(5, request.WorkersQuantity);
        Assert.Equal("Website chat", request.CreatedBy);
        Assert.True(await context.RequestNotes.AsNoTracking().AnyAsync(n => n.RequestId == requestId));
        Startup.EmailService.Verify(e => e.SendEmail(It.Is<EmailParams>(p => p.Subject.StartsWith("Staffing request from"))), Times.Never);
    }

    [Fact]
    public async Task SendMessage_WhenOnlyTheCompanyNameIsSimilarToAMasterAgencyClient_CreatesTheRequestForReview()
    {
        var client = FakeData.FakeCompanyProfile(fullName: "Borealis Freight International", companyEmail: "owner@borealis-intl.test");
        client.Active = true;
        client.Agency.AgencyType = AgencyType.Master;
        var role = FakeData.FakeJobPositionRate(client, "Forklift Operator");
        var inactive = FakeData.FakeCompanyProfile(fullName: "Borealis Frieght Former", companyEmail: "owner@borealis-former.test");
        inactive.Active = false;
        inactive.Agency.AgencyType = AgencyType.Master;
        var ofRegularAgency = FakeData.FakeCompanyProfile(fullName: "Borealis Frieght Regional", companyEmail: "owner@borealis-regional.test");
        ofRegularAgency.Active = true;
        ofRegularAgency.Agency.AgencyType = AgencyType.Regular;
        using (var scope = factory.Services.CreateScope())
        {
            var seed = scope.ServiceProvider.GetRequiredService<CovenantContext>();
            seed.CompanyProfiles.AddRange(client, inactive, ofRegularAgency);
            seed.CompanyProfileJobPositionRates.Add(role);
            await seed.SaveChangesAsync();
        }
        var conversationId = await SeedConversation();

        var response = await _client.PostAsJsonAsync(MessagesUrl(conversationId), new SendChatMessageModel { Message = $"{FakeChatModelClient.ConfirmLead} someone@unknown-domain.test|Borealis Frieght" });

        response.EnsureSuccessStatusCode();
        Assert.Equal(
            [ChatStreamEvent.Delta("Sent: True"), ChatStreamEvent.Done()],
            ParseEvents(await response.Content.ReadAsStringAsync()));
        var context = factory.Services.GetRequiredService<CovenantContext>();
        var requestId = await context.ChatConversations.AsNoTracking().Where(c => c.Id == conversationId).Select(c => c.RequestId).SingleAsync();
        Assert.NotNull(requestId);
        var request = await context.Requests.AsNoTracking().SingleAsync(r => r.Id == requestId);
        Assert.Equal(client.Id, request.CompanyProfileId);
        Assert.Equal(RequestStatus.PendingReview, request.Status);
        Assert.Equal(role.Id, request.JobPositionRateId);
    }

    [Fact]
    public async Task SendMessage_WhenTheEmailDomainBelongsToAClientOfARegularAgency_EmailsTheLead()
    {
        Startup.EmailService.Invocations.Clear();
        var company = FakeData.FakeCompanyProfile(fullName: "Regional Client", companyEmail: "owner@regionalclient.test");
        company.Active = true;
        company.Agency.AgencyType = AgencyType.Regular;
        using (var scope = factory.Services.CreateScope())
        {
            var seed = scope.ServiceProvider.GetRequiredService<CovenantContext>();
            seed.CompanyProfiles.Add(company);
            seed.CompanyProfileJobPositionRates.Add(FakeData.FakeJobPositionRate(company, "Forklift Operator"));
            await seed.SaveChangesAsync();
        }
        var conversationId = await SeedConversation();

        var response = await _client.PostAsJsonAsync(MessagesUrl(conversationId), new SendChatMessageModel { Message = $"{FakeChatModelClient.ConfirmLead} someone@regionalclient.test|Zenith Unrelated" });

        response.EnsureSuccessStatusCode();
        var context = factory.Services.GetRequiredService<CovenantContext>();
        Assert.Null(await context.ChatConversations.AsNoTracking().Where(c => c.Id == conversationId).Select(c => c.RequestId).SingleAsync());
        Startup.EmailService.Verify(e => e.SendEmail(It.Is<EmailParams>(p => p.Subject == "Staffing request from Zenith Unrelated")), Times.Once);
    }

    [Fact]
    public async Task UploadResume_Pdf_StoresItAndGivesItsDetailsToTheAssistant()
    {
        var conversationId = await SeedConversation();

        var response = await _client.PostAsync(ResumeUrl(conversationId), ResumeFile("resume.pdf"));

        response.EnsureSuccessStatusCode();
        var model = await response.Content.ReadFromJsonAsync<ChatResumeModel>();
        Assert.Equal("resume.pdf", model.FileName);
        Assert.True(model.DetailsRead);
        var context = factory.Services.GetRequiredService<CovenantContext>();
        var conversation = await context.ChatConversations.AsNoTracking().SingleAsync(c => c.Id == conversationId);
        Assert.EndsWith(".pdf", conversation.ResumeFileName);
        Assert.Equal("Full name: Luis Mora\nCity: Toronto\nSkills: Forklift", conversation.ResumeDetails);

        var reply = await _client.PostAsJsonAsync(MessagesUrl(conversationId), new SendChatMessageModel { Message = FakeChatModelClient.ShowPrompt });

        Assert.Contains("<resume>\nFull name: Luis Mora", ParseEvents(await reply.Content.ReadAsStringAsync())[0].Text);
    }

    [Fact]
    public async Task UploadResume_OtherFormatOrMissingFile_ReturnsBadRequest()
    {
        var conversationId = await SeedConversation();

        var wrongFormat = await _client.PostAsync(ResumeUrl(conversationId), ResumeFile("resume.exe"));
        var noFile = await _client.PostAsync(ResumeUrl(conversationId), new MultipartFormDataContent { { new StringContent("x"), "note" } });

        Assert.Equal(HttpStatusCode.BadRequest, wrongFormat.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noFile.StatusCode);
    }

    [Fact]
    public async Task UploadResume_UnknownConversation_ReturnsNotFound()
    {
        var response = await _client.PostAsync(ResumeUrl(Guid.NewGuid()), ResumeFile("resume.pdf"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task SendMessage_WhenTheModelSubmitsTheCandidate_QueuesTheApplicationWithTheResumeOnce()
    {
        var city = FakeData.FakeCity();
        city.Value = "Chatville";
        using (var scope = factory.Services.CreateScope())
        {
            var seed = scope.ServiceProvider.GetRequiredService<CovenantContext>();
            seed.Cities.Add(city);
            await seed.SaveChangesAsync();
        }
        var conversationId = await SeedConversation();
        (await _client.PostAsync(ResumeUrl(conversationId), ResumeFile("resume.docx"))).EnsureSuccessStatusCode();

        var first = await _client.PostAsJsonAsync(MessagesUrl(conversationId), new SendChatMessageModel { Message = $"{FakeChatModelClient.ConfirmCandidate} luis.chat@mail.test" });
        var second = await _client.PostAsJsonAsync(MessagesUrl(conversationId), new SendChatMessageModel { Message = $"{FakeChatModelClient.ConfirmCandidate} luis.chat@mail.test" });

        Assert.Equal([ChatStreamEvent.Delta("Sent: True"), ChatStreamEvent.Done()], ParseEvents(await first.Content.ReadAsStringAsync()));
        Assert.Equal([ChatStreamEvent.Delta("Sent: False"), ChatStreamEvent.Done()], ParseEvents(await second.Content.ReadAsStringAsync()));
        Startup.Publisher.Verify(
            p => p.SendMessageAsync(
                It.Is<CandidateViewModel>(c =>
                    c.Email == "luis.chat@mail.test" && c.FullName == "Luis Mora" && c.CityId == city.Id &&
                    c.Phone == "416 555-0100" && c.FileName.EndsWith(".docx") && c.RequestId == null),
                It.IsAny<string>(),
                It.IsAny<IReadOnlyDictionary<string, object>>()),
            Times.Once);
        var context = factory.Services.GetRequiredService<CovenantContext>();
        Assert.NotNull(await context.ChatConversations.AsNoTracking().Where(c => c.Id == conversationId).Select(c => c.CandidateSubmittedAt).SingleAsync());
    }

    private sealed class FakeChatModelClient : IChatModelClient
    {
        public const string ConfirmLead = "Yes, that is correct";
        public const string ConfirmCandidate = "Register me";
        public const string ShowPrompt = "Show prompt";

        public Task<ChatResumeDetails> ReadResume(byte[] pdf, CancellationToken cancellationToken) =>
            Task.FromResult(new ChatResumeDetails { FullName = "Luis Mora", City = "Toronto", Skills = ["Forklift"] });

        public async IAsyncEnumerable<string> StreamReply(ChatModelRequest request, Func<ChatToolCall, Task<ChatToolResult>> executeTool, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var message = request.Messages[^1].Content;
            if (message == ShowPrompt)
            {
                yield return request.SystemPrompt[ChatSystemPrompt.SystemFor(ChatSite.Covenant).Length..];
                yield break;
            }
            if (message.StartsWith(ConfirmCandidate))
            {
                var candidate = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(new
                {
                    full_name = "Luis Mora",
                    email = message[ConfirmCandidate.Length..].Trim(),
                    city = "Chatville, ON",
                    phone = "(416) 555-0100",
                    skills = "Forklift",
                    has_vehicle = true
                }));
                var submitted = await executeTool(new ChatToolCall("call-2", SubmitCandidateTool.Name, candidate));
                yield return $"Sent: {!submitted.IsError}";
                yield break;
            }
            if (!message.StartsWith(ConfirmLead))
            {
                yield return "Sure,";
                yield return " in which city?";
                yield break;
            }
            var details = message[ConfirmLead.Length..].Trim().Split('|');
            var input = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(new
            {
                company_name = details.Length > 1 ? details[1] : "Acme Logistics",
                contact_name = "Ana Diaz",
                email = details[0].Length > 0 ? details[0] : "ana@acme.com",
                position = "Forklift operator",
                workers_needed = 5,
                city = "Toronto, ON",
                start_date = "2099-01-05"
            }));
            var result = await executeTool(new ChatToolCall("call-1", request.Tools[0].Name, input));
            yield return $"Sent: {!result.IsError}";
        }
    }

    public class Startup
    {
        public static readonly Mock<IEmailService> EmailService = new();
        public static readonly Mock<IMessagePublisher> Publisher = new();

        public void ConfigureServices(IServiceCollection services)
        {
            services.AddDefaultTestConfiguration();
            EmailService.Setup(e => e.SendEmail(It.IsAny<EmailParams>())).ReturnsAsync(true);
            services.RemoveAll<IEmailService>();
            services.AddSingleton(EmailService.Object);
            var renderer = new Mock<IRazorViewToStringRenderer>();
            renderer.Setup(r => r.RenderViewToStringAsync(It.IsAny<string>(), It.IsAny<CompanyLeadEmailModel>())).ReturnsAsync("<p>lead</p>");
            services.AddSingleton(renderer.Object);
            var files = new Mock<IFilesContainer>();
            files.Setup(f => f.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>())).ReturnsAsync(Result.Ok());
            services.RemoveAll<IFilesContainer>();
            services.AddSingleton(files.Object);
            services.RemoveAll<IMessagePublisher>();
            services.AddSingleton(Publisher.Object);
            services.AddTestDatabase();
            services.Configure<ChatConfiguration>(c =>
            {
                c.Enabled = true;
                c.MaxUserMessages = MaxUserMessages;
            });
            services.RemoveAll<IChatModelClient>();
            services.AddSingleton<IChatModelClient, FakeChatModelClient>();
        }

        public void Configure(IApplicationBuilder app)
        {
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseEndpoints(endpoints => endpoints.MapControllers());
        }
    }
}
