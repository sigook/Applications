using System.Text.Json;

namespace Covenant.Common.Models.Chats;

public record ChatToolCall(string Id, string Name, IReadOnlyDictionary<string, JsonElement> Input);
