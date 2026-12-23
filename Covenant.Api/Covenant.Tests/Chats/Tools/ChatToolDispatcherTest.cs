using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using Covenant.Common.Models.Chats;
using Covenant.Core.BL.Interfaces.Chats.Tools;
using Covenant.Core.BL.Services.Chats.Tools;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Text.Json;
using Xunit;

namespace Covenant.Tests.Chats.Tools;

public class ChatToolDispatcherTest
{
    private readonly ChatConversation _conversation = ChatConversation.Start(ChatSite.Covenant, DateTime.Now);
    private readonly Mock<IChatTool> _first = Tool("first_tool", "First failed");
    private readonly Mock<IChatTool> _second = Tool("second_tool", "Second failed");
    private readonly ChatToolDispatcher _sut;

    public ChatToolDispatcherTest() =>
        _sut = new ChatToolDispatcher([_first.Object, _second.Object], NullLogger<ChatToolDispatcher>.Instance);

    private static Mock<IChatTool> Tool(string name, string failure)
    {
        var tool = new Mock<IChatTool>();
        tool.Setup(t => t.Definition).Returns(new ChatToolDefinition(name, name, []));
        tool.Setup(t => t.FailureMessage).Returns(failure);
        return tool;
    }

    private static ChatToolCall Call(string name) => new("call-1", name, new Dictionary<string, JsonElement>());

    [Fact]
    public void Definitions_KeepTheRegistrationOrder()
    {
        Assert.Equal(["first_tool", "second_tool"], _sut.Definitions.Select(d => d.Name));
    }

    [Fact]
    public async Task Execute_RunsTheToolWithTheCallName()
    {
        var call = Call("second_tool");
        _second.Setup(t => t.Execute(_conversation, call.Input)).ReturnsAsync(ChatToolResult.Ok("done"));

        var result = await _sut.Execute(_conversation, call);

        Assert.Equal(ChatToolResult.Ok("done"), result);
        _first.Verify(t => t.Execute(It.IsAny<ChatConversation>(), It.IsAny<IReadOnlyDictionary<string, JsonElement>>()), Times.Never);
    }

    [Fact]
    public async Task Execute_WhenTheToolThrows_ReturnsItsFailureMessage()
    {
        _first.Setup(t => t.Execute(It.IsAny<ChatConversation>(), It.IsAny<IReadOnlyDictionary<string, JsonElement>>())).ThrowsAsync(new InvalidOperationException("down"));

        var result = await _sut.Execute(_conversation, Call("first_tool"));

        Assert.True(result.IsError);
        Assert.Equal("First failed", result.Content);
    }

    [Fact]
    public async Task Execute_UnknownTool_ReturnsAnError()
    {
        var result = await _sut.Execute(_conversation, Call("delete_everything"));

        Assert.True(result.IsError);
        Assert.Contains("delete_everything", result.Content);
    }
}
