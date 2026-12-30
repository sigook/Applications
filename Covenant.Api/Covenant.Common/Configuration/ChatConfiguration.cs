namespace Covenant.Common.Configuration;

public class ChatConfiguration
{
    public bool Enabled { get; set; }
    public string Resource { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string ChatModel { get; set; } = string.Empty;
    public string ResumeModel { get; set; } = string.Empty;
    public int MaxUserMessages { get; set; } = 30;
    public int MaxMessageLength { get; set; } = 2000;
    public int MaxSearchJobs { get; set; } = 40;
    public int MaxOutputTokens { get; set; } = 4096;
    public int RetentionDaysWithoutOutcome { get; set; } = 30;
    public int RetentionDaysWithOutcome { get; set; } = 90;
}
