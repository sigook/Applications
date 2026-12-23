using System.Text.Json;

namespace Covenant.Tests.Chats.Tools;

internal static class ChatToolInput
{
    public static IReadOnlyDictionary<string, JsonElement> From(object input) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(input));
}
