using Covenant.Common.Entities.Chats;
using Covenant.Common.Models.Chats;
using Covenant.Common.Utils.Extensions;
using Covenant.Core.BL.Interfaces.Chats.Tools;
using System.Text.Json;
using Covenant.Core.BL.Interfaces.Chats.Tools.Candidates;

namespace Covenant.Core.BL.Services.Chats.Tools.Candidates;

public class SearchOpenJobsTool(IChatCandidateService chatCandidateService) : IChatTool
{
    public const string Name = "search_open_jobs";
    public const string NoOpenJobs = "No open positions match. Tell the visitor that nothing matches right now and offer to register them so the team can invite them when a matching position opens.";
    public const string OpenJobsFound = "Open positions (mention only these, with their job numbers):";
    public const string JobsNotAvailable = "The open positions could not be checked right now. Offer to register the visitor so the team can contact them.";

    public ChatToolDefinition Definition { get; } = new(
        Name,
        "Looks up the positions that are open right now. Call it when a job seeker says what kind of work they want or where they are, before describing any position. Leave a parameter out to search without that filter.",
        [
            new("job_title", ChatToolParameter.StringType, "Kind of job, in one or two words, for example forklift or general labour.", false),
            new("city", ChatToolParameter.StringType, "City where the visitor wants to work.", false)
        ]);

    public string FailureMessage => JobsNotAvailable;

    public async Task<ChatToolResult> Execute(ChatConversation conversation, IReadOnlyDictionary<string, JsonElement> input)
    {
        var jobs = await chatCandidateService.SearchOpenJobs(input.Text("job_title"), input.Text("city"));
        if (jobs.Count == 0) return ChatToolResult.Ok(NoOpenJobs);
        var lines = jobs.Select(j => string.Join(" | ", new[] { $"Job number {j.NumberId}", j.Title, j.Location, j.Type, j.Shift, j.Salary }.Where(v => !string.IsNullOrWhiteSpace(v))));
        return ChatToolResult.Ok($"{OpenJobsFound}\n{string.Join("\n", lines)}");
    }
}
