namespace Covenant.Common.Models.Requests.Agencies;

public class InvitationRecipientModel
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string Email { get; set; }
    public string City { get; set; }
    public List<string> Skills { get; set; } = [];
}
