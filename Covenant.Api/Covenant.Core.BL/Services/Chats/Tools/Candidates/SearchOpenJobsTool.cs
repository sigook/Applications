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
    public const string NoOpenJobs = "There are no open positions anywhere right now. Offer to save the visitor's details so the team can invite them when a matching position opens.";
    public const string NoOpenJobsInProvince = "No open positions in that province or state. If the name was misspelled or abbreviated, search again with the full name. Otherwise tell the visitor, mention a nearby place from this list if there is one, and offer to save their details for the team. Open positions by province or state:";
    public const string OpenJobsFound = "Every open position in that province or state. Choose the ones that fit by meaning; if none fits the job or city, say so and offer the closest ones (mention only these, with their job numbers):";
    public const string MoreJobsOpen = "Only {0} of the {1} open positions there are listed, closest titles first. If none fits, search again with another job title before saying there is nothing.";
    public const string JobsNotAvailable = "The open positions could not be checked right now. Offer to save the visitor's details so the team can contact them.";

    public ChatToolDefinition Definition { get; } = new(
        Name,
        "Lists the positions that are open right now in one province or state. Call it once you know what kind of work a job seeker wants and where, before describing any position or saying there is none.",
        [
            new("province", ChatToolParameter.StringType, "Full English name of the Canadian province or US state where the visitor wants to work, for example Ontario or Virginia. Work it out from the city or abbreviation they gave; ask them only if it is unclear.", true),
            new("job_title", ChatToolParameter.StringType, "Kind of job in English, in one or two words, with the spelling corrected. It orders the results and never hides positions.", false)
        ]);

    public string FailureMessage => JobsNotAvailable;

    public async Task<ChatToolResult> Execute(ChatConversation conversation, IReadOnlyDictionary<string, JsonElement> input)
    {
        var result = await chatCandidateService.SearchOpenJobs(input.Text("province"), input.Text("job_title"));
        if (result.Jobs.Count == 0)
        {
            if (result.OpenByProvince.Count == 0) return ChatToolResult.Ok(NoOpenJobs);
            return ChatToolResult.Ok($"{NoOpenJobsInProvince}\n{string.Join("\n", result.OpenByProvince.Select(p => $"{p.Province}: {p.Count}"))}");
        }

        var lines = result.Jobs
            .Select(j => string.Join(" | ", new[] { $"Job number {j.NumberId}", j.Title, j.Location, j.Type, j.Shift, j.Salary }.Where(v => !string.IsNullOrWhiteSpace(v))))
            .ToList();
        if (result.Total > result.Jobs.Count) lines.Add(string.Format(MoreJobsOpen, result.Jobs.Count, result.Total));
        return ChatToolResult.Ok($"{OpenJobsFound}\n{string.Join("\n", lines)}");
    }
}
