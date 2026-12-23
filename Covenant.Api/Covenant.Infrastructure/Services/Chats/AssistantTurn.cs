using Anthropic.Models.Messages;
using Covenant.Common.Models.Chats;

namespace Covenant.Infrastructure.Services.Chats;

internal sealed class AssistantTurn
{
    private readonly SortedDictionary<long, AssistantTurnBlock> blocks = [];

    public long InputTokens { get; private set; }
    public long CacheReadTokens { get; private set; }
    public long CacheWriteTokens { get; private set; }
    public long OutputTokens { get; private set; }

    public string Read(RawMessageStreamEvent streamEvent)
    {
        if (streamEvent.TryPickStart(out var messageStart))
        {
            InputTokens = messageStart.Message.Usage.InputTokens;
            CacheReadTokens = messageStart.Message.Usage.CacheReadInputTokens ?? 0;
            CacheWriteTokens = messageStart.Message.Usage.CacheCreationInputTokens ?? 0;
            OutputTokens = messageStart.Message.Usage.OutputTokens;
            return null;
        }
        if (streamEvent.TryPickDelta(out var messageDelta))
        {
            OutputTokens = messageDelta.Usage.OutputTokens;
            return null;
        }
        if (streamEvent.TryPickContentBlockStart(out var start))
        {
            blocks[start.Index] = AssistantTurnBlock.From(start.ContentBlock);
            return null;
        }
        if (!streamEvent.TryPickContentBlockDelta(out var delta) || !blocks.TryGetValue(delta.Index, out var block)) return null;
        if (delta.Delta.TryPickText(out var text))
        {
            block.Text.Append(text.Text);
            return text.Text;
        }
        if (delta.Delta.TryPickInputJson(out var inputJson)) block.Text.Append(inputJson.PartialJson);
        else if (delta.Delta.TryPickThinking(out var thinking)) block.Text.Append(thinking.Thinking);
        else if (delta.Delta.TryPickSignature(out var signature)) block.Signature = signature.Signature;
        return null;
    }

    public IReadOnlyList<ChatToolCall> ToolCalls() =>
        blocks.Values.Where(b => b.Kind == AssistantTurnBlockKind.ToolUse).Select(b => new ChatToolCall(b.Id, b.Name, b.Input())).ToList();

    public List<ContentBlockParam> ToContent()
    {
        var content = new List<ContentBlockParam>();
        foreach (var block in blocks.Values)
        {
            switch (block.Kind)
            {
                case AssistantTurnBlockKind.Text when block.Text.Length > 0:
                    content.Add(new TextBlockParam { Text = block.Text.ToString() });
                    break;
                case AssistantTurnBlockKind.Thinking:
                    content.Add(new ThinkingBlockParam { Thinking = block.Text.ToString(), Signature = block.Signature });
                    break;
                case AssistantTurnBlockKind.RedactedThinking:
                    content.Add(new RedactedThinkingBlockParam { Data = block.Data });
                    break;
                case AssistantTurnBlockKind.ToolUse:
                    content.Add(new ToolUseBlockParam { ID = block.Id, Name = block.Name, Input = block.Input() });
                    break;
            }
        }
        return content;
    }
}
