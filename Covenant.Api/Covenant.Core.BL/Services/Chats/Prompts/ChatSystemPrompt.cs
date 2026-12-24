using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Covenant.Core.BL.Services.Chats.Prompts;

public static partial class ChatSystemPrompt
{
    public const string Resource = "Covenant.Core.BL.Chats.chat-prompt.md";

    private static readonly string[] RequiredSections =
    [
        "covenant.introduction", "covenant.names", "sigook.introduction", "sigook.names", "instructions",
        "resume.read", "resume.unread", "outcomes", "outcomes.company-lead", "outcomes.candidate", "today"
    ];

    public static IReadOnlyDictionary<string, string> Sections { get; } = ReadSections();

    private static readonly string CovenantSystem = BuildSystem("covenant");
    private static readonly string SigookSystem = BuildSystem("sigook");

    public static string SystemFor(ChatSite site) => site == ChatSite.Sigook ? SigookSystem : CovenantSystem;

    public static string For(ChatConversation conversation, DateTime today)
    {
        List<string> parts = [SystemFor(conversation.Site)];
        if (conversation.ResumeFileName is not null)
            parts.Add(string.IsNullOrWhiteSpace(conversation.ResumeDetails)
                ? Sections["resume.unread"]
                : Fill(Sections["resume.read"], new() { ["details"] = conversation.ResumeDetails }));

        List<string> done = [];
        if (conversation.CompanyLeadSubmittedAt is not null) done.Add(Sections["outcomes.company-lead"]);
        if (conversation.CandidateSubmittedAt is not null) done.Add(Sections["outcomes.candidate"]);
        if (done.Count > 0) parts.Add(Fill(Sections["outcomes"], new() { ["done"] = string.Join("\n", done) }));

        var date = today.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture);
        return $"{string.Join("\n\n", parts)}\n{Fill(Sections["today"], new() { ["date"] = date })}";
    }

    private static string BuildSystem(string site)
    {
        var values = Sections[$"{site}.names"]
            .Split('\n')
            .Select(line => line.Split(':', 2))
            .ToDictionary(pair => pair[0].Trim(), pair => pair[1].Trim());
        values["introduction"] = Sections[$"{site}.introduction"];
        return Fill(Sections["instructions"], values);
    }

    private static string Fill(string template, Dictionary<string, string> values) =>
        Placeholder().Replace(template, match => values.TryGetValue(match.Groups[1].Value, out var value)
            ? value
            : throw new InvalidOperationException($"No value for {match.Value} in {Resource}"));

    private static Dictionary<string, string> ReadSections()
    {
        using var stream = typeof(ChatSystemPrompt).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException($"Missing embedded resource {Resource}");
        using var reader = new StreamReader(stream);
        var sections = new Dictionary<string, string>();
        string name = null;
        List<string> lines = [];
        foreach (var line in reader.ReadToEnd().ReplaceLineEndings("\n").Split('\n'))
        {
            if (!line.StartsWith("## "))
            {
                lines.Add(line);
                continue;
            }
            if (name is not null) sections[name] = string.Join("\n", lines).Trim();
            name = line[3..].Trim();
            lines = [];
        }
        if (name is not null) sections[name] = string.Join("\n", lines).Trim();

        var missing = RequiredSections.Except(sections.Keys).ToList();
        if (missing.Count > 0) throw new InvalidOperationException($"{Resource} is missing sections: {string.Join(", ", missing)}");
        return sections;
    }

    [GeneratedRegex(@"\{([a-z]+)\}")]
    private static partial Regex Placeholder();
}
