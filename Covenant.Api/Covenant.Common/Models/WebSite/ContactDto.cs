using Covenant.Common.Enums;

namespace Covenant.Common.Models.Website;

public class ContactDto : ICaptchaPayload
{
    public string Title { get; set; }
    public string Name { get; set; }
    public string Email { get; set; }
    public string Phone { get; set; }
    public string Company { get; set; }
    public string Location { get; set; }
    public string Message { get; set; }
    public string Subject { get; set; }
    public string CaptchaResponse { get; set; }
    public EmailSettingName EmailSetting { get; set; }
}
