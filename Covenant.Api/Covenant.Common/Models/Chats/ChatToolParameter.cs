namespace Covenant.Common.Models.Chats;

public record ChatToolParameter(string Name, string Type, string Description, bool Required)
{
    public const string StringType = "string";
    public const string IntegerType = "integer";
    public const string BooleanType = "boolean";
}
