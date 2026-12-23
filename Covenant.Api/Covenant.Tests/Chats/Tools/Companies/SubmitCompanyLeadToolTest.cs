using Covenant.Api.Validators.Chats;
using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using Covenant.Common.Interfaces;
using Covenant.Common.Models.Chats;
using Covenant.Common.Models.Notifications;
using Covenant.Common.Repositories.Chats;
using Microsoft.Extensions.Time.Testing;
using Moq;
using System.Text.Json;
using Xunit;
using Covenant.Core.BL.Interfaces.Chats.Tools.Companies;
using Covenant.Core.BL.Services.Chats.Tools.Companies;

namespace Covenant.Tests.Chats.Tools.Companies;

public class SubmitCompanyLeadToolTest
{
    private readonly Mock<IChatRepository> _chatRepository = new();
    private readonly Mock<IChatCompanyRequestService> _companyRequestService = new();
    private readonly Mock<IRazorViewToStringRenderer> _renderer = new();
    private readonly Mock<IEmailService> _emailService = new();
    private readonly FakeTimeProvider _timeProvider = new();
    private readonly ChatConversation _conversation;
    private readonly SubmitCompanyLeadTool _sut;
    private CompanyLeadEmailModel _renderedModel;
    private EmailParams _sentEmail;

    public SubmitCompanyLeadToolTest()
    {
        var now = _timeProvider.GetLocalNow().DateTime;
        _conversation = ChatConversation.Start(ChatSite.Covenant, now);
        _conversation.AddMessage(ChatRole.User, "We need 5 forklift operators", now);
        _conversation.AddMessage(ChatRole.Assistant, "In which city?", now);
        _renderer
            .Setup(r => r.RenderViewToStringAsync(SubmitCompanyLeadTool.CompanyLeadView, It.IsAny<CompanyLeadEmailModel>()))
            .Callback((string _, CompanyLeadEmailModel model) => _renderedModel = model)
            .ReturnsAsync("<p>lead</p>");
        _emailService
            .Setup(e => e.SendEmail(It.IsAny<EmailParams>()))
            .Callback((EmailParams email) => _sentEmail = email)
            .ReturnsAsync(true);
        _companyRequestService
            .Setup(s => s.TryCreateRequest(It.IsAny<CompanyLeadModel>(), It.IsAny<Guid>()))
            .ReturnsAsync(ChatCompanyRequestResult.NoMatch);
        _sut = new SubmitCompanyLeadTool(
            _chatRepository.Object,
            _companyRequestService.Object,
            new CompanyLeadModelValidator(),
            _renderer.Object,
            _emailService.Object,
            _timeProvider);
    }

    private static IReadOnlyDictionary<string, JsonElement> ValidLead(object workersNeeded = null, string email = "ana@acme.com") => ChatToolInput.From(new
    {
        company_name = " Acme Logistics ",
        contact_name = "Ana Diaz",
        email,
        phone = "416 555 0100",
        industry = "Logistics",
        position = "Forklift operator",
        workers_needed = workersNeeded ?? 5,
        city = "Toronto, ON",
        start_date = "next Monday",
        shift = "Mon-Fri 7am-3pm",
        notes = "Night shift"
    });

    [Fact]
    public void Definition_DescribesTheRequiredFields()
    {
        Assert.Equal(SubmitCompanyLeadTool.Name, _sut.Definition.Name);
        Assert.Equal(
            ["company_name", "contact_name", "email", "position", "workers_needed", "city"],
            _sut.Definition.Parameters.Where(p => p.Required).Select(p => p.Name));
        Assert.Equal(ChatToolParameter.IntegerType, _sut.Definition.Parameters.Single(p => p.Name == "workers_needed").Type);
        Assert.Equal(SubmitCompanyLeadTool.CompanyLeadNotSent, _sut.FailureMessage);
    }

    [Fact]
    public async Task Execute_ExistingClient_CreatesTheRequestInsteadOfEmailingTheLead()
    {
        var requestId = Guid.NewGuid();
        _companyRequestService
            .Setup(s => s.TryCreateRequest(It.Is<CompanyLeadModel>(l => l.Email == "ana@acme.com" && l.Shift == "Mon-Fri 7am-3pm"), _conversation.Id))
            .ReturnsAsync(ChatCompanyRequestResult.Created(requestId, "Acme Logistics", ChatCompanyRequestService.RecognizedByEmail));

        var result = await _sut.Execute(_conversation, ValidLead());

        Assert.False(result.IsError);
        Assert.Equal(SubmitCompanyLeadTool.CompanyLeadSent, result.Content);
        Assert.Equal(requestId, _conversation.RequestId);
        Assert.Equal(_timeProvider.GetLocalNow().DateTime, _conversation.CompanyLeadSubmittedAt);
        _emailService.Verify(e => e.SendEmail(It.IsAny<EmailParams>()), Times.Never);
        _chatRepository.Verify(r => r.SaveChangesAsync(), Times.Once);
    }

    [Fact]
    public async Task Execute_ExistingClientWithoutRequest_EmailsTheLeadWithTheMatchAndTheReason()
    {
        _companyRequestService
            .Setup(s => s.TryCreateRequest(It.IsAny<CompanyLeadModel>(), It.IsAny<Guid>()))
            .ReturnsAsync(ChatCompanyRequestResult.NotCreated(["Acme Logistics"], ChatCompanyRequestService.RoleNotMatched, ChatCompanyRequestService.RecognizedByName));

        var result = await _sut.Execute(_conversation, ValidLead());

        Assert.False(result.IsError);
        Assert.Equal(["Acme Logistics"], _renderedModel.MatchedCompanies);
        Assert.Equal(ChatCompanyRequestService.RoleNotMatched, _renderedModel.RequestNotCreatedReason);
        Assert.Equal(ChatCompanyRequestService.RecognizedByName, _renderedModel.RecognizedBy);
        Assert.Null(_conversation.RequestId);
        _emailService.Verify(e => e.SendEmail(It.IsAny<EmailParams>()), Times.Once);
    }

    [Fact]
    public async Task Execute_WorkAddressNeeded_AsksForItWithoutSendingOrClosingTheConversation()
    {
        _companyRequestService
            .Setup(s => s.TryCreateRequest(It.IsAny<CompanyLeadModel>(), It.IsAny<Guid>()))
            .ReturnsAsync(ChatCompanyRequestResult.AskWorkAddress);

        var result = await _sut.Execute(_conversation, ValidLead());

        Assert.True(result.IsError);
        Assert.Equal(SubmitCompanyLeadTool.WorkAddressNeeded, result.Content);
        Assert.Null(_conversation.CompanyLeadSubmittedAt);
        _emailService.Verify(e => e.SendEmail(It.IsAny<EmailParams>()), Times.Never);
        _chatRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }

    [Fact]
    public async Task Execute_InvalidLead_DoesNotLookForAnExistingClient()
    {
        var result = await _sut.Execute(_conversation, ValidLead(email: "not-an-email"));

        Assert.True(result.IsError);
        _companyRequestService.Verify(s => s.TryCreateRequest(It.IsAny<CompanyLeadModel>(), It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Execute_EmailsTheTeamWithTheLeadAndTheTranscript()
    {
        var result = await _sut.Execute(_conversation, ValidLead());

        Assert.False(result.IsError);
        Assert.Equal(SubmitCompanyLeadTool.CompanyLeadSent, result.Content);
        Assert.Equal("Acme Logistics", _renderedModel.Lead.CompanyName);
        Assert.Equal("ana@acme.com", _renderedModel.Lead.Email);
        Assert.Equal(5, _renderedModel.Lead.WorkersNeeded);
        Assert.Equal(ChatSite.Covenant, _renderedModel.Site);
        Assert.Equal(
            [new ChatPromptMessage(ChatRole.User, "We need 5 forklift operators"), new ChatPromptMessage(ChatRole.Assistant, "In which city?")],
            _renderedModel.Transcript);
        Assert.Equal("Staffing request from Acme Logistics", _sentEmail.Subject);
        Assert.Equal("<p>lead</p>", _sentEmail.Message);
        Assert.Equal(string.Empty, _sentEmail.Email);
        Assert.Equal(EmailSettingName.CovenantNotification, _sentEmail.EmailSettingName);
        Assert.Equal(_timeProvider.GetLocalNow().DateTime, _conversation.CompanyLeadSubmittedAt);
        _chatRepository.Verify(r => r.SaveChangesAsync(), Times.Once);
    }

    [Fact]
    public async Task Execute_FromTheSigookSite_UsesTheSigookMailbox()
    {
        var conversation = ChatConversation.Start(ChatSite.Sigook, _timeProvider.GetLocalNow().DateTime);

        await _sut.Execute(conversation, ValidLead());

        Assert.Equal(EmailSettingName.SigookNotification, _sentEmail.EmailSettingName);
    }

    [Fact]
    public async Task Execute_AcceptsTheWorkerCountAsText()
    {
        var result = await _sut.Execute(_conversation, ValidLead(workersNeeded: "12"));

        Assert.False(result.IsError);
        Assert.Equal(12, _renderedModel.Lead.WorkersNeeded);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    public async Task Execute_InvalidEmail_ReturnsAnErrorWithoutSending(string email)
    {
        var result = await _sut.Execute(_conversation, ValidLead(email: email));

        Assert.True(result.IsError);
        Assert.Contains("Email", result.Content);
        Assert.Null(_conversation.CompanyLeadSubmittedAt);
        _emailService.Verify(e => e.SendEmail(It.IsAny<EmailParams>()), Times.Never);
    }

    [Fact]
    public async Task Execute_MissingFields_ReturnsAnErrorWithoutSending()
    {
        var result = await _sut.Execute(_conversation, ChatToolInput.From(new { company_name = "Acme", workers_needed = "many" }));

        Assert.True(result.IsError);
        _emailService.Verify(e => e.SendEmail(It.IsAny<EmailParams>()), Times.Never);
    }

    [Fact]
    public async Task Execute_SecondTime_IsRejectedWithoutSendingAgain()
    {
        await _sut.Execute(_conversation, ValidLead());

        var result = await _sut.Execute(_conversation, ValidLead());

        Assert.True(result.IsError);
        Assert.Equal(SubmitCompanyLeadTool.CompanyLeadAlreadySent, result.Content);
        _emailService.Verify(e => e.SendEmail(It.IsAny<EmailParams>()), Times.Once);
    }

    [Fact]
    public async Task Execute_WhenTheEmailIsNotSent_ReturnsAnErrorAndCanBeRetried()
    {
        _emailService.Setup(e => e.SendEmail(It.IsAny<EmailParams>())).ReturnsAsync(false);

        var result = await _sut.Execute(_conversation, ValidLead());

        Assert.True(result.IsError);
        Assert.Equal(SubmitCompanyLeadTool.CompanyLeadNotSent, result.Content);
        Assert.Null(_conversation.CompanyLeadSubmittedAt);
    }
}
