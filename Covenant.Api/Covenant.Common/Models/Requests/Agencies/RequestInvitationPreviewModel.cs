namespace Covenant.Common.Models.Requests.Agencies;

public class RequestInvitationPreviewModel
{
    public Guid RequestId { get; set; }
    public int NumberId { get; set; }
    public string JobTitle { get; set; }
    public string JobPosition { get; set; }
    public string RequestCity { get; set; }
    public string RequestProvince { get; set; }
    public List<string> SkillTerms { get; set; } = [];
    public List<string> Cities { get; set; } = [];
    public bool CanBeSent { get; set; }
    public List<string> Warnings { get; set; } = [];
    public List<InvitationRecipientModel> Workers { get; set; } = [];
    public List<InvitationRecipientModel> Candidates { get; set; } = [];
}
