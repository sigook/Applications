using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using Covenant.Core.BL.Services.Chats.Prompts;
using Xunit;

namespace Covenant.Tests.Chats.Prompts;

public class ChatSystemPromptTest
{
    private static readonly DateTime Today = new(2026, 3, 10);
    private static readonly string System = ChatSystemPrompt.SystemFor(ChatSite.Covenant);
    private const string TodayLine = "\nToday is Tuesday, March 10, 2026.";

    private static string Section(string name) => ChatSystemPrompt.Sections[name];

    private static string Outcomes(params string[] done) =>
        Section("outcomes").Replace("{done}", string.Join("\n", done.Select(Section)));

    private static ChatConversation Conversation(ChatSite site = ChatSite.Covenant) => ChatConversation.Start(site, Today);

    [Fact]
    public void WithoutAResume_IsTheSystemPromptAndTheDate()
    {
        Assert.Equal($"{System}{TodayLine}", ChatSystemPrompt.For(Conversation(), Today));
    }

    [Fact]
    public void WithAResumeThatWasRead_AddsItsDetailsAsData()
    {
        var conversation = Conversation();
        conversation.AttachResume("resume.pdf", "Full name: Luis Mora {done}", Today);

        var prompt = ChatSystemPrompt.For(conversation, Today);

        Assert.Equal($"{System}\n\n{Section("resume.read").Replace("{details}", "Full name: Luis Mora {done}")}{TodayLine}", prompt);
        Assert.Contains("<resume>\nFull name: Luis Mora {done}\n</resume>", prompt);
    }

    [Fact]
    public void CovenantSite_SpeaksAsTheCovenantTeam()
    {
        Assert.StartsWith(Section("covenant.introduction"), System);
        Assert.Contains("handled personally by the Covenant team", System);
        Assert.Contains("Only state facts about Covenant Group and Sigook that", System);
    }

    [Fact]
    public void SigookSite_NeverNamesCovenant()
    {
        var prompt = ChatSystemPrompt.For(Conversation(ChatSite.Sigook), Today);

        Assert.StartsWith(Section("sigook.introduction"), prompt);
        Assert.Contains("handled personally by the Sigook team", prompt);
        Assert.DoesNotContain("Covenant", prompt);
        Assert.EndsWith(TodayLine, prompt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void WithAResumeThatWasNotRead_SaysItWasAttached(string details)
    {
        var conversation = Conversation();
        conversation.AttachResume("resume.docx", details, Today);

        Assert.Equal($"{System}\n\n{Section("resume.unread")}{TodayLine}", ChatSystemPrompt.For(conversation, Today));
    }

    [Fact]
    public void AfterTheCompanyLeadWasSent_ListsItAsDone()
    {
        var conversation = Conversation();
        conversation.MarkCompanyLeadSubmitted(Today);

        var prompt = ChatSystemPrompt.For(conversation, Today);

        Assert.Equal($"{System}\n\n{Outcomes("outcomes.company-lead")}{TodayLine}", prompt);
    }

    [Fact]
    public void AfterAnExistingClientRequestWasCreated_ListsTheCompanyLeadAsDone()
    {
        var conversation = Conversation();
        conversation.MarkCompanyRequestCreated(Guid.NewGuid(), Today);

        Assert.Contains(Section("outcomes.company-lead"), ChatSystemPrompt.For(conversation, Today));
    }

    [Fact]
    public void AfterBothOutcomes_ListsThemAfterTheResume()
    {
        var conversation = Conversation();
        conversation.AttachResume("resume.docx", null, Today);
        conversation.MarkCompanyLeadSubmitted(Today);
        conversation.MarkCandidateSubmitted(Today);

        var prompt = ChatSystemPrompt.For(conversation, Today);

        Assert.Equal($"{System}\n\n{Section("resume.unread")}\n\n{Outcomes("outcomes.company-lead", "outcomes.candidate")}{TodayLine}", prompt);
    }

    [Theory]
    [InlineData(ChatSite.Covenant)]
    [InlineData(ChatSite.Sigook)]
    public void SystemPrompt_HasEveryPlaceholderFilled(ChatSite site)
    {
        var system = ChatSystemPrompt.SystemFor(site);

        Assert.DoesNotMatch(@"\{[a-z]+\}", system);
        Assert.DoesNotContain("\r", system);
        Assert.DoesNotContain("## ", system);
    }

    [Fact]
    public void System_ClosesBrieflyOnceTheRequestIsDone()
    {
        Assert.Contains("answer with one short closing line", System);
        Assert.Contains("do not correct or revisit earlier messages, and do not call any tool", System);
    }
}
