using Covenant.Common.Entities.Chats;
using Covenant.Common.Models.Chats;
using Covenant.Common.Utils.Extensions;
using Covenant.Common.Repositories.Chats;
using Covenant.Core.BL.Interfaces.Chats.Tools;
using System.Text.Json;
using Covenant.Core.BL.Interfaces.Chats.Tools.Candidates;

namespace Covenant.Core.BL.Services.Chats.Tools.Candidates;

public class SubmitCandidateTool(
    IChatRepository chatRepository,
    IChatCandidateService chatCandidateService,
    TimeProvider timeProvider) : IChatTool
{
    public const string Name = "submit_candidate";
    public const string CandidateSent = "The visitor's information was received. Tell them the team will contact them when there is a match, and do not send it again.";
    public const string CandidateAlreadySent = "The visitor's information was already sent in this conversation. Do not send it again; tell them the team already has it.";
    public const string CandidateNotSent = "The information could not be sent. Apologize and ask the visitor to apply from the open positions page of this website instead.";

    public ChatToolDefinition Definition { get; } = new(
        Name,
        "Registers a job seeker as a candidate so the team can invite them to matching positions, and applies them to a position when job_number is given. The resume attached in this chat, if any, is included automatically. Call it once, only after the visitor has confirmed the details and agreed to be contacted. It fails when a required field is missing or a value is not valid.",
        [
            new("full_name", ChatToolParameter.StringType, "Full name of the visitor.", true),
            new("email", ChatToolParameter.StringType, "Email address of the visitor.", true),
            new("city", ChatToolParameter.StringType, "City where the visitor lives.", true),
            new("phone", ChatToolParameter.StringType, "Phone number with 10 digits, if they gave one.", false),
            new("skills", ChatToolParameter.StringType, "Main skills or job types, separated by commas, each one or two words.", false),
            new("has_vehicle", ChatToolParameter.BooleanType, "Whether the visitor has their own vehicle, if they said so.", false),
            new("job_number", ChatToolParameter.StringType, "Job number of the position the visitor chose from the search_open_jobs results, if any.", false)
        ]);

    public string FailureMessage => CandidateNotSent;

    public async Task<ChatToolResult> Execute(ChatConversation conversation, IReadOnlyDictionary<string, JsonElement> input)
    {
        if (conversation.CandidateSubmittedAt is not null) return ChatToolResult.Error(CandidateAlreadySent);

        var candidate = new ChatCandidateModel
        {
            FullName = input.Text("full_name"),
            Email = input.Text("email"),
            City = input.Text("city"),
            Phone = input.Text("phone"),
            Skills = input.Text("skills"),
            HasVehicle = input.Flag("has_vehicle"),
            JobNumber = input.Text("job_number")
        };
        var result = await chatCandidateService.Submit(candidate, conversation.ResumeFileName);
        if (!result) return ChatToolResult.Error($"The information was not sent. {string.Join(" ", result.Errors.Select(e => e.Message))}");

        conversation.MarkCandidateSubmitted(timeProvider.GetLocalNow().DateTime);
        await chatRepository.SaveChangesAsync();
        return ChatToolResult.Ok(CandidateSent);
    }
}
