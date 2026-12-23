namespace Covenant.Common.Models.Chats;

public record ChatStreamEvent(string Type, string Text)
{
    public const string DeltaType = "delta";
    public const string DoneType = "done";
    public const string ErrorType = "error";

    public static ChatStreamEvent Delta(string text) => new(DeltaType, text);
    public static ChatStreamEvent Done() => new(DoneType, string.Empty);
    public static ChatStreamEvent Error(string text) => new(ErrorType, text);
}
