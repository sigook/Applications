using Covenant.Api.Validators.Chats;
using Covenant.Common.Configuration;
using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using Covenant.Common.Interfaces;
using Covenant.Common.Models.Chats;
using Covenant.Common.Repositories.Chats;
using Covenant.Core.BL.Interfaces.Chats;
using Covenant.Core.BL.Interfaces.Chats.Tools;
using Covenant.Core.BL.Services.Chats;
using Covenant.Core.BL.Services.Chats.Prompts;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

namespace Covenant.Tests.Chats;

public class ChatServiceTest
{
    private readonly Mock<IChatRepository> _chatRepository = new();
    private readonly Mock<IChatModelClient> _chatModelClient = new();
    private readonly Mock<IChatToolDispatcher> _chatToolDispatcher = new();
    private static readonly IReadOnlyList<ChatToolDefinition> Tools = [new("a_tool", "Does something", [])];
    private readonly FakeTimeProvider _timeProvider = new();
    private readonly ChatConfiguration _configuration = new() { Enabled = true, MaxUserMessages = 2, MaxMessageLength = 10 };
    private readonly ChatConversation _conversation;
    private ChatModelRequest _sentRequest;
    private Func<ChatToolCall, Task<ChatToolResult>> _executeTool;

    public ChatServiceTest()
    {
        _conversation = ChatConversation.Start(ChatSite.Covenant, _timeProvider.GetLocalNow().DateTime);
        _chatToolDispatcher.Setup(t => t.Definitions).Returns(Tools);
        _chatRepository.Setup(r => r.GetConversation(_conversation.Id)).ReturnsAsync(_conversation);
        ModelReplies(new[] { "Hello", " there" }.ToAsyncEnumerable());
    }

    private ChatService Sut() => new(
        _chatRepository.Object,
        _chatModelClient.Object,
        _chatToolDispatcher.Object,
        Options.Create(_configuration),
        _timeProvider,
        NullLogger<ChatService>.Instance);

    private void ModelReplies(IAsyncEnumerable<string> deltas) =>
        _chatModelClient
            .Setup(c => c.StreamReply(It.IsAny<ChatModelRequest>(), It.IsAny<Func<ChatToolCall, Task<ChatToolResult>>>(), It.IsAny<CancellationToken>()))
            .Callback((ChatModelRequest request, Func<ChatToolCall, Task<ChatToolResult>> executeTool, CancellationToken _) =>
            {
                _sentRequest = request;
                _executeTool = executeTool;
            })
            .Returns(deltas);

    private static async IAsyncEnumerable<string> FailAfter(string first)
    {
        yield return first;
        await Task.Yield();
        throw new InvalidOperationException("model down");
    }

    private async Task<List<ChatStreamEvent>> Send(string message)
    {
        var result = await Sut().SendMessage(_conversation.Id, message, CancellationToken.None);
        Assert.True(result);
        return await result.Value.ToListAsync();
    }

    [Fact]
    public async Task StartConversation_WhenDisabled_Fails()
    {
        _configuration.Enabled = false;

        var result = await Sut().StartConversation(ChatSite.Sigook);

        Assert.False(result);
        Assert.Equal(ChatService.ChatUnavailable, result.StringErrors);
        _chatRepository.Verify(r => r.Create(It.IsAny<ChatConversation>()), Times.Never);
    }

    [Fact]
    public async Task StartConversation_StoresANewConversation()
    {
        ChatConversation created = null;
        _chatRepository.Setup(r => r.Create(It.IsAny<ChatConversation>())).Callback((ChatConversation c) => created = c);

        var result = await Sut().StartConversation(ChatSite.Sigook);

        Assert.True(result);
        Assert.Equal(created.Id, result.Value.Id);
        Assert.Equal(ChatSite.Sigook, created.Site);
        Assert.Equal(_timeProvider.GetLocalNow().DateTime, created.CreatedAt);
        _chatRepository.Verify(r => r.SaveChangesAsync(), Times.Once);
    }

    [Fact]
    public async Task SendMessage_WhenDisabled_Fails()
    {
        _configuration.Enabled = false;

        var result = await Sut().SendMessage(_conversation.Id, "Hi", CancellationToken.None);

        Assert.False(result);
        Assert.Equal(ChatService.ChatUnavailable, result.StringErrors);
    }

    [Fact]
    public async Task SendMessage_UnknownConversation_IsNotFound()
    {
        var result = await Sut().SendMessage(Guid.NewGuid(), "Hi", CancellationToken.None);

        Assert.False(result);
        Assert.True(result.IsNotFound);
    }

    [Fact]
    public async Task SendMessage_AfterTheMessageLimit_FailsWithoutCallingTheModel()
    {
        await Send("One");
        await Send("Two");

        var result = await Sut().SendMessage(_conversation.Id, "Three", CancellationToken.None);

        Assert.False(result);
        Assert.Equal(ChatService.ConversationLimitReached, result.StringErrors);
        Assert.Equal(2, _conversation.CountUserMessages());
        _chatModelClient.Verify(c => c.StreamReply(It.IsAny<ChatModelRequest>(), It.IsAny<Func<ChatToolCall, Task<ChatToolResult>>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task SendMessage_StreamsTheReplyAndStoresBothMessages()
    {
        var events = await Send("  Hi  ");

        Assert.Equal(
            [ChatStreamEvent.Delta("Hello"), ChatStreamEvent.Delta(" there"), ChatStreamEvent.Done()],
            events);
        Assert.Collection(
            _conversation.Messages,
            m => { Assert.Equal(ChatRole.User, m.Role); Assert.Equal("Hi", m.Content); },
            m => { Assert.Equal(ChatRole.Assistant, m.Role); Assert.Equal("Hello there", m.Content); });
        _chatRepository.Verify(r => r.Create(It.IsAny<ChatMessage>()), Times.Exactly(2));
        _chatRepository.Verify(r => r.SaveChangesAsync(), Times.Exactly(2));
    }

    [Fact]
    public async Task SendMessage_SendsTheWholeConversationInOrder()
    {
        await Send("First");
        _timeProvider.Advance(TimeSpan.FromSeconds(5));

        await Send("Second");

        Assert.Equal(
            [
                new ChatPromptMessage(ChatRole.User, "First"),
                new ChatPromptMessage(ChatRole.Assistant, "Hello there"),
                new ChatPromptMessage(ChatRole.User, "Second")
            ],
            _sentRequest.Messages);
    }

    [Fact]
    public async Task SendMessage_GivesTheModelTheSystemPromptAndTheTools()
    {
        await Send("Hi");

        Assert.StartsWith(ChatSystemPrompt.SystemFor(ChatSite.Covenant), _sentRequest.SystemPrompt);
        Assert.EndsWith($"Today is {_timeProvider.GetLocalNow().DateTime:dddd, MMMM d, yyyy}.", _sentRequest.SystemPrompt);
        Assert.Same(Tools, _sentRequest.Tools);
    }

    [Fact]
    public async Task SendMessage_RunsToolCallsAgainstTheConversation()
    {
        var call = new ChatToolCall("call-1", "a_tool", new Dictionary<string, System.Text.Json.JsonElement>());
        var expected = ChatToolResult.Ok("done");
        _chatToolDispatcher.Setup(t => t.Execute(_conversation, call)).ReturnsAsync(expected);
        await Send("Hi");

        var result = await _executeTool(call);

        Assert.Same(expected, result);
    }

    [Fact]
    public async Task SendMessage_WhenTheModelFails_EmitsAnErrorAndStoresNoReply()
    {
        ModelReplies(FailAfter("Hel"));

        var events = await Send("Hi");

        Assert.Equal([ChatStreamEvent.Delta("Hel"), ChatStreamEvent.Error(ChatService.ReplyFailed)], events);
        Assert.DoesNotContain(_conversation.Messages, m => m.Role == ChatRole.Assistant);
    }

    [Fact]
    public async Task SendMessage_WhenTheModelSaysNothing_AnswersWithTheFallback()
    {
        ModelReplies(AsyncEnumerable.Empty<string>());

        var events = await Send("Hi");

        Assert.Equal([ChatStreamEvent.Delta(ChatService.EmptyReply), ChatStreamEvent.Done()], events);
        Assert.Contains(_conversation.Messages, m => m.Role == ChatRole.Assistant && m.Content == ChatService.EmptyReply);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("   ", false)]
    [InlineData("12345678901", false)]
    [InlineData("1234567890", true)]
    public void MessageValidator_RequiresTextWithinTheConfiguredLength(string message, bool valid)
    {
        var validator = new SendChatMessageModelValidator(Options.Create(_configuration));

        var result = validator.Validate(new SendChatMessageModel { Message = message });

        Assert.Equal(valid, result.IsValid);
    }
}
