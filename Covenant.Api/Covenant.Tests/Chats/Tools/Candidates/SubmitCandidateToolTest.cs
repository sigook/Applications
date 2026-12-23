using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using Covenant.Common.Functionals;
using Covenant.Common.Models.Chats;
using Covenant.Common.Repositories.Chats;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;
using Covenant.Core.BL.Interfaces.Chats.Tools.Candidates;
using Covenant.Core.BL.Services.Chats.Tools.Candidates;

namespace Covenant.Tests.Chats.Tools.Candidates;

public class SubmitCandidateToolTest
{
    private readonly Mock<IChatRepository> _chatRepository = new();
    private readonly Mock<IChatCandidateService> _candidateService = new();
    private readonly FakeTimeProvider _timeProvider = new();
    private readonly ChatConversation _conversation;
    private readonly SubmitCandidateTool _sut;

    public SubmitCandidateToolTest()
    {
        _conversation = ChatConversation.Start(ChatSite.Covenant, _timeProvider.GetLocalNow().DateTime);
        _sut = new SubmitCandidateTool(_chatRepository.Object, _candidateService.Object, _timeProvider);
    }

    [Fact]
    public void Definition_DescribesTheRequiredFields()
    {
        Assert.Equal(SubmitCandidateTool.Name, _sut.Definition.Name);
        Assert.Equal(["full_name", "email", "city"], _sut.Definition.Parameters.Where(p => p.Required).Select(p => p.Name));
        Assert.Equal(ChatToolParameter.BooleanType, _sut.Definition.Parameters.Single(p => p.Name == "has_vehicle").Type);
        Assert.Equal(SubmitCandidateTool.CandidateNotSent, _sut.FailureMessage);
    }

    [Fact]
    public async Task Execute_SendsTheDetailsWithTheAttachedResumeAndClosesTheApplication()
    {
        _conversation.AttachResume("resume.pdf", null, _timeProvider.GetLocalNow().DateTime);
        ChatCandidateModel sent = null;
        _candidateService
            .Setup(s => s.Submit(It.IsAny<ChatCandidateModel>(), "resume.pdf"))
            .Callback((ChatCandidateModel model, string _) => sent = model)
            .ReturnsAsync(Result.Ok());

        var result = await _sut.Execute(_conversation, ChatToolInput.From(new
        {
            full_name = "Luis Mora",
            email = "luis@mail.com",
            city = "Toronto",
            phone = "4165550100",
            skills = "Forklift, Packing",
            has_vehicle = true,
            job_number = 101
        }));

        Assert.False(result.IsError);
        Assert.Equal(SubmitCandidateTool.CandidateSent, result.Content);
        Assert.Equal("Luis Mora", sent.FullName);
        Assert.Equal("luis@mail.com", sent.Email);
        Assert.Equal("Toronto", sent.City);
        Assert.Equal("4165550100", sent.Phone);
        Assert.Equal("Forklift, Packing", sent.Skills);
        Assert.True(sent.HasVehicle);
        Assert.Equal("101", sent.JobNumber);
        Assert.Equal(_timeProvider.GetLocalNow().DateTime, _conversation.CandidateSubmittedAt);
        _chatRepository.Verify(r => r.SaveChangesAsync(), Times.Once);
    }

    [Fact]
    public async Task Execute_WhenTheDetailsAreNotValid_ReportsTheProblemWithoutClosingTheApplication()
    {
        _candidateService
            .Setup(s => s.Submit(It.IsAny<ChatCandidateModel>(), null))
            .ReturnsAsync(Result.Fail(ChatCandidateService.CityNotFound));

        var result = await _sut.Execute(_conversation, ChatToolInput.From(new { full_name = "Luis Mora", email = "luis@mail.com", city = "Atlantis" }));

        Assert.True(result.IsError);
        Assert.Contains(ChatCandidateService.CityNotFound, result.Content);
        Assert.Null(_conversation.CandidateSubmittedAt);
        _chatRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }

    [Fact]
    public async Task Execute_Twice_IsRejectedTheSecondTime()
    {
        _conversation.MarkCandidateSubmitted(_timeProvider.GetLocalNow().DateTime);

        var result = await _sut.Execute(_conversation, ChatToolInput.From(new { full_name = "Luis Mora", email = "luis@mail.com", city = "Toronto" }));

        Assert.True(result.IsError);
        Assert.Equal(SubmitCandidateTool.CandidateAlreadySent, result.Content);
        _candidateService.Verify(s => s.Submit(It.IsAny<ChatCandidateModel>(), It.IsAny<string>()), Times.Never);
    }
}
