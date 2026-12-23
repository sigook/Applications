using Covenant.Common.Enums;
using Covenant.Core.BL.Services.Chats.Prompts;
using Xunit;

namespace Covenant.Tests.Chats.Prompts;

public class ChatSystemPromptTest
{
    private static readonly DateTime Today = new(2026, 3, 10);
    private static readonly string System = ChatSystemPrompt.SystemFor(ChatSite.Covenant);
    private const string TodayLine = "\nToday is Tuesday, March 10, 2026.";

    [Fact]
    public void WithoutAResume_IsTheSystemPromptAndTheDate()
    {
        Assert.Equal($"{System}{TodayLine}", ChatSystemPrompt.For(ChatSite.Covenant, Today, false, "ignored"));
    }

    [Fact]
    public void WithAResumeThatWasRead_AddsItsDetailsAsData()
    {
        var prompt = ChatSystemPrompt.For(ChatSite.Covenant, Today, true, "Full name: Luis Mora");

        Assert.Equal($"{System}\n\n{ChatSystemPrompt.ResumeRead}\n<resume>\nFull name: Luis Mora\n</resume>{TodayLine}", prompt);
    }

    [Fact]
    public void CovenantSite_SpeaksAsTheCovenantTeam()
    {
        Assert.StartsWith(ChatSystemPrompt.CovenantIntroduction, System);
        Assert.Contains("handled personally by the Covenant team", System);
        Assert.Contains("Only state facts about Covenant Group and Sigook that", System);
    }

    [Fact]
    public void SigookSite_NeverNamesCovenant()
    {
        var prompt = ChatSystemPrompt.For(ChatSite.Sigook, Today, false, null);

        Assert.StartsWith(ChatSystemPrompt.SigookIntroduction, prompt);
        Assert.Contains("handled personally by the Sigook team", prompt);
        Assert.DoesNotContain("Covenant", prompt);
        Assert.EndsWith(TodayLine, prompt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void WithAResumeThatWasNotRead_SaysItWasAttached(string details)
    {
        Assert.Equal($"{System}\n\n{ChatSystemPrompt.ResumeAttached}{TodayLine}", ChatSystemPrompt.For(ChatSite.Covenant, Today, true, details));
    }
}
