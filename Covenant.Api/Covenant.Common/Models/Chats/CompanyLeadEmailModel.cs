using Covenant.Common.Enums;

namespace Covenant.Common.Models.Chats;

public class CompanyLeadEmailModel
{
    public ChatSite Site { get; set; }
    public CompanyLeadModel Lead { get; set; }
    public IReadOnlyList<string> MatchedCompanies { get; set; } = [];
    public string RequestNotCreatedReason { get; set; }
    public string RecognizedBy { get; set; }
    public IReadOnlyList<ChatPromptMessage> Transcript { get; set; } = [];
}
