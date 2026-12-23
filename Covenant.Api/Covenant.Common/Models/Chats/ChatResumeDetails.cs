namespace Covenant.Common.Models.Chats;

public class ChatResumeDetails
{
    public string FullName { get; set; }
    public string Email { get; set; }
    public string Phone { get; set; }
    public string City { get; set; }
    public IList<string> Skills { get; set; }
    public string Summary { get; set; }
}
