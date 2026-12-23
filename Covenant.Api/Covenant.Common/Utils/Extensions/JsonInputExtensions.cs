using System.Text.Json;

namespace Covenant.Common.Utils.Extensions;

public static class JsonInputExtensions
{
    extension(IReadOnlyDictionary<string, JsonElement> input)
    {
        public string Text(string name) =>
            input.TryGetValue(name, out var value) ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString()?.Trim(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null
            } : null;

        public int Number(string name)
        {
            if (!input.TryGetValue(name, out var value)) return 0;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number;
            return value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out var parsed) ? parsed : 0;
        }

        public bool Flag(string name) => input.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.True;
    }
}
