using Anthropic.Models.Messages;
using Covenant.Common.Configuration;
using Covenant.Common.Enums;
using Covenant.Common.Models.Chats;
using Covenant.Infrastructure.Services.Chats;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Text.Json;
using Xunit;

namespace Covenant.Tests.Chats;

public class FoundryChatModelClientTest
{
    private const string ToolName = "search_open_jobs";
    private const string FinalText = "Here is what I found.";

    private static readonly ChatModelRequest Request = new(
        "system",
        [new ChatPromptMessage(ChatRole.User, "Any forklift jobs?")],
        [new ChatToolDefinition(ToolName, "Searches jobs.", [])]);

    private sealed class ScriptedClient(bool ignoresToolChoice) : FoundryChatModelClient(
        Options.Create(new ChatConfiguration { ChatModel = "model", MaxOutputTokens = 100 }),
        NullLogger<FoundryChatModelClient>.Instance)
    {
        public List<bool> ToolsAllowed { get; } = [];

        protected override async IAsyncEnumerable<RawMessageStreamEvent> CreateStreaming(MessageCreateParams parameters, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            var allowed = !parameters.ToolChoice.TryPickNone(out _);
            ToolsAllowed.Add(allowed);
            if (allowed || ignoresToolChoice)
            {
                yield return Event($$$$"""{"type":"content_block_start","index":0,"content_block":{"type":"tool_use","id":"toolu_{{{{ToolsAllowed.Count}}}}","name":"{{{{ToolName}}}}","input":{}}}""");
                yield return Event("""{"type":"content_block_delta","index":0,"delta":{"type":"input_json_delta","partial_json":"{}"}}""");
                yield break;
            }
            yield return Event("""{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""");
            yield return Event($$$"""{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"{{{FinalText}}}"}}""");
        }

        private static RawMessageStreamEvent Event(string json) => JsonSerializer.Deserialize<RawMessageStreamEvent>(json);
    }

    private static async Task<(List<string> Text, int ToolCalls)> Run(ScriptedClient client)
    {
        var toolCalls = 0;
        var text = new List<string>();
        await foreach (var delta in client.StreamReply(Request, _ => { toolCalls++; return Task.FromResult(ChatToolResult.Ok("No open positions match.")); }, CancellationToken.None))
        {
            text.Add(delta);
        }
        return (text, toolCalls);
    }

    [Fact]
    public async Task StreamReply_OnTheLastRound_DisallowsToolsSoTheModelAnswersWithText()
    {
        var client = new ScriptedClient(ignoresToolChoice: false);

        var (text, toolCalls) = await Run(client);

        Assert.Equal([.. Enumerable.Repeat(true, FoundryChatModelClient.MaxToolRounds - 1), false], client.ToolsAllowed);
        Assert.Equal(FoundryChatModelClient.MaxToolRounds - 1, toolCalls);
        Assert.Equal([FinalText], text);
    }

    [Fact]
    public async Task StreamReply_WhenTheModelStillCallsAToolOnTheLastRound_DoesNotExecuteIt()
    {
        var client = new ScriptedClient(ignoresToolChoice: true);

        var (_, toolCalls) = await Run(client);

        Assert.Equal(FoundryChatModelClient.MaxToolRounds, client.ToolsAllowed.Count);
        Assert.Equal(FoundryChatModelClient.MaxToolRounds - 1, toolCalls);
    }
}
