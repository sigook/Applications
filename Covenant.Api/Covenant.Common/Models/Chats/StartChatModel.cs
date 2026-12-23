using Covenant.Common.Enums;
using Covenant.Common.Models.Website;

namespace Covenant.Common.Models.Chats;

public class StartChatModel : ICaptchaPayload
{
    public ChatSite Site { get; set; }
    public string CaptchaResponse { get; set; }
}
