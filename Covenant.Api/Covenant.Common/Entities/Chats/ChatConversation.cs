using Covenant.Common.Enums;

namespace Covenant.Common.Entities.Chats;

public class ChatConversation
{
    private ChatConversation() { }

    public Guid Id { get; private set; }
    public ChatSite Site { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? CompanyLeadSubmittedAt { get; private set; }
    public Guid? RequestId { get; private set; }
    public string ResumeFileName { get; private set; }
    public string ResumeDetails { get; private set; }
    public DateTime? CandidateSubmittedAt { get; private set; }
    public ICollection<ChatMessage> Messages { get; private set; } = new List<ChatMessage>();

    public static ChatConversation Start(ChatSite site, DateTime now) => new()
    {
        Id = Guid.NewGuid(),
        Site = site,
        CreatedAt = now,
        UpdatedAt = now
    };

    public int CountUserMessages() => Messages.Count(m => m.Role == ChatRole.User);

    public ChatMessage AddMessage(ChatRole role, string content, DateTime now)
    {
        var message = new ChatMessage(Id, role, content, now);
        Messages.Add(message);
        UpdatedAt = now;
        return message;
    }

    public void MarkCompanyLeadSubmitted(DateTime now)
    {
        CompanyLeadSubmittedAt = now;
        UpdatedAt = now;
    }

    public void AttachResume(string fileName, string details, DateTime now)
    {
        ResumeFileName = fileName;
        ResumeDetails = details;
        UpdatedAt = now;
    }

    public void MarkCandidateSubmitted(DateTime now)
    {
        CandidateSubmittedAt = now;
        UpdatedAt = now;
    }

    public void MarkCompanyRequestCreated(Guid requestId, DateTime now)
    {
        RequestId = requestId;
        MarkCompanyLeadSubmitted(now);
    }
}
