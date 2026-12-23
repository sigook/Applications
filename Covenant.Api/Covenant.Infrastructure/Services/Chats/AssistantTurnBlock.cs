using Anthropic.Models.Messages;
using System.Text;
using System.Text.Json;

namespace Covenant.Infrastructure.Services.Chats;

internal sealed class AssistantTurnBlock
{
    public AssistantTurnBlockKind Kind { get; private init; }
    public StringBuilder Text { get; } = new();
    public string Id { get; private init; }
    public string Name { get; private init; }
    public string Data { get; private init; }
    public string Signature { get; set; } = string.Empty;

    public static AssistantTurnBlock From(RawContentBlockStartEventContentBlock start)
    {
        if (start.TryPickText(out _)) return new AssistantTurnBlock { Kind = AssistantTurnBlockKind.Text };
        if (start.TryPickThinking(out var thinking)) return new AssistantTurnBlock { Kind = AssistantTurnBlockKind.Thinking, Signature = thinking.Signature };
        if (start.TryPickRedactedThinking(out var redacted)) return new AssistantTurnBlock { Kind = AssistantTurnBlockKind.RedactedThinking, Data = redacted.Data };
        if (start.TryPickToolUse(out var toolUse)) return new AssistantTurnBlock { Kind = AssistantTurnBlockKind.ToolUse, Id = toolUse.ID, Name = toolUse.Name };
        return new AssistantTurnBlock { Kind = AssistantTurnBlockKind.Other };
    }

    public Dictionary<string, JsonElement> Input()
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(Text.Length == 0 ? "{}" : Text.ToString()) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
