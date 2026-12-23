using Covenant.Common.Configuration;
using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using Covenant.Common.Functionals;
using Covenant.Common.Interfaces;
using Covenant.Common.Interfaces.Storage;
using Covenant.Common.Models.Chats;
using Covenant.Common.Repositories.Chats;
using Covenant.Core.BL.Services.Chats;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

namespace Covenant.Tests.Chats;

public class ChatResumeServiceTest
{
    private const int MaximumFileSize = 100;
    private readonly Mock<IChatRepository> _chatRepository = new();
    private readonly Mock<IChatModelClient> _modelClient = new();
    private readonly Mock<IFilesContainer> _filesContainer = new();
    private readonly FakeTimeProvider _timeProvider = new();
    private readonly ChatConfiguration _configuration = new() { Enabled = true };
    private readonly ChatConversation _conversation;
    private readonly ChatResumeService _sut;
    private string _uploadedBlob;

    public ChatResumeServiceTest()
    {
        _conversation = ChatConversation.Start(ChatSite.Covenant, _timeProvider.GetLocalNow().DateTime);
        _chatRepository.Setup(r => r.GetConversation(_conversation.Id)).ReturnsAsync(_conversation);
        _filesContainer
            .Setup(f => f.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>()))
            .Callback((Stream _, string name) => _uploadedBlob = name)
            .ReturnsAsync(Result.Ok());
        _modelClient
            .Setup(m => m.ReadResume(It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResumeDetails
            {
                FullName = "Luis\n Mora",
                Email = "luis@mail.com",
                Phone = "",
                City = "Toronto",
                Skills = ["Forklift", " ", "Packing"],
                Summary = new string('x', ChatResumeService.MaxSummaryLength + 50)
            });
        _sut = new ChatResumeService(
            _chatRepository.Object,
            _modelClient.Object,
            _filesContainer.Object,
            Options.Create(_configuration),
            Options.Create(new FilesConfiguration { MaximumFileSize = MaximumFileSize }),
            _timeProvider,
            NullLogger<ChatResumeService>.Instance);
    }

    private static MemoryStream File(int size = 10) => new(new byte[size]);

    private Task<Result<ChatResumeModel>> Upload(Stream resume, string fileName = "My Resume.PDF", Guid? conversationId = null) =>
        _sut.UploadResume(conversationId ?? _conversation.Id, resume, fileName, CancellationToken.None);

    [Fact]
    public async Task Pdf_IsStoredReadAndAttachedToTheConversation()
    {
        var result = await Upload(File());

        Assert.True(result);
        Assert.Equal("My Resume.PDF", result.Value.FileName);
        Assert.True(result.Value.DetailsRead);
        Assert.EndsWith(".pdf", _uploadedBlob);
        Assert.Equal(_uploadedBlob, _conversation.ResumeFileName);
        Assert.Equal(
            $"Full name: Luis Mora\nEmail: luis@mail.com\nCity: Toronto\nSkills: Forklift, Packing\nSummary: {new string('x', ChatResumeService.MaxSummaryLength)}",
            _conversation.ResumeDetails);
        _chatRepository.Verify(r => r.SaveChangesAsync(), Times.Once);
        _filesContainer.Verify(f => f.DeleteFileIfExists(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SecondResume_ReplacesTheFirstAndDeletesItsFile()
    {
        await Upload(File());
        var first = _uploadedBlob;

        await Upload(File(), "other.docx");

        Assert.NotEqual(first, _conversation.ResumeFileName);
        Assert.Null(_conversation.ResumeDetails);
        _filesContainer.Verify(f => f.DeleteFileIfExists(first), Times.Once);
    }

    [Theory]
    [InlineData("resume.doc")]
    [InlineData("resume.docx")]
    public async Task WordFile_IsStoredWithoutBeingRead(string fileName)
    {
        var result = await Upload(File(), fileName);

        Assert.True(result);
        Assert.False(result.Value.DetailsRead);
        Assert.NotNull(_conversation.ResumeFileName);
        _modelClient.Verify(m => m.ReadResume(It.IsAny<byte[]>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PdfThatCannotBeRead_IsStillAttachedWithoutDetails()
    {
        _modelClient.Setup(m => m.ReadResume(It.IsAny<byte[]>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("model down"));

        var result = await Upload(File());

        Assert.True(result);
        Assert.False(result.Value.DetailsRead);
        Assert.NotNull(_conversation.ResumeFileName);
        Assert.Null(_conversation.ResumeDetails);
    }

    [Fact]
    public async Task PdfWithNothingReadable_HasNoDetails()
    {
        _modelClient.Setup(m => m.ReadResume(It.IsAny<byte[]>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ChatResumeDetails());

        var result = await Upload(File());

        Assert.False(result.Value.DetailsRead);
    }

    [Fact]
    public async Task CancelledWhileReading_Propagates()
    {
        _modelClient.Setup(m => m.ReadResume(It.IsAny<byte[]>(), It.IsAny<CancellationToken>())).ThrowsAsync(new OperationCanceledException());

        await Assert.ThrowsAsync<OperationCanceledException>(() => Upload(File()));
    }

    [Fact]
    public async Task ChatDisabled_Fails()
    {
        _configuration.Enabled = false;

        var result = await Upload(File());

        Assert.Equal(ChatService.ChatUnavailable, result.Errors.Single().Message);
    }

    [Fact]
    public async Task WithoutAFile_Fails()
    {
        Assert.Equal(ChatResumeService.ResumeRequired, (await Upload(null)).Errors.Single().Message);
        Assert.Equal(ChatResumeService.ResumeRequired, (await Upload(File(0))).Errors.Single().Message);
    }

    [Theory]
    [InlineData("resume.exe")]
    [InlineData("resume")]
    [InlineData(null)]
    public async Task OtherFormats_AreRejectedWithoutStoringThem(string fileName)
    {
        var result = await Upload(File(), fileName);

        Assert.Equal(ChatResumeService.InvalidFormat, result.Errors.Single().Message);
        _filesContainer.Verify(f => f.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task FileOverTheSizeLimit_IsRejected()
    {
        var result = await Upload(File(MaximumFileSize + 1));

        Assert.False(result);
        _filesContainer.Verify(f => f.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UnknownConversation_IsNotFound()
    {
        var result = await Upload(File(), conversationId: Guid.NewGuid());

        Assert.True(result.IsNotFound);
    }

    [Fact]
    public async Task ConversationThatAlreadyApplied_IsRejected()
    {
        _conversation.MarkCandidateSubmitted(_timeProvider.GetLocalNow().DateTime);

        var result = await Upload(File());

        Assert.Equal(ChatResumeService.AlreadyApplied, result.Errors.Single().Message);
    }

    [Fact]
    public async Task StorageFailure_FailsWithoutAttachingAnything()
    {
        _filesContainer.Setup(f => f.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>())).ReturnsAsync(Result.Fail("storage down"));

        var result = await Upload(File());

        Assert.False(result);
        Assert.Null(_conversation.ResumeFileName);
        _chatRepository.Verify(r => r.SaveChangesAsync(), Times.Never);
    }
}
