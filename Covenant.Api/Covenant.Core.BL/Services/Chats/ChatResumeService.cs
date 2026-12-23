using Covenant.Common.Configuration;
using Covenant.Common.Functionals;
using Covenant.Common.Interfaces;
using Covenant.Common.Interfaces.Storage;
using Covenant.Common.Models.Chats;
using Covenant.Common.Repositories.Chats;
using Covenant.Common.Resources;
using Covenant.Common.Utils.Extensions;
using Covenant.Core.BL.Interfaces.Chats;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Covenant.Core.BL.Services.Chats;

public class ChatResumeService(
    IChatRepository chatRepository,
    IChatModelClient chatModelClient,
    IFilesContainer filesContainer,
    IOptions<ChatConfiguration> chatOptions,
    IOptions<FilesConfiguration> filesOptions,
    TimeProvider timeProvider,
    ILogger<ChatResumeService> logger) : IChatResumeService
{
    public const string ResumeRequired = "Attach a resume file";
    public const string InvalidFormat = "The resume must be a PDF or Word file";
    public const string AlreadyApplied = "This conversation already sent an application";
    public const string PdfExtension = ".pdf";
    public const int MaxFieldLength = 200;
    public const int MaxSummaryLength = 600;
    public const int MaxSkills = 15;

    private static readonly string[] ResumeExtensions = [PdfExtension, ".doc", ".docx"];
    private readonly ChatConfiguration configuration = chatOptions.Value;
    private readonly FilesConfiguration filesConfiguration = filesOptions.Value;

    public async Task<Result<ChatResumeModel>> UploadResume(Guid conversationId, Stream resume, string fileName, CancellationToken cancellationToken)
    {
        if (!configuration.Enabled) return Result.Fail<ChatResumeModel>(ChatService.ChatUnavailable);
        if (resume is null) return Result.Fail<ChatResumeModel>(ResumeRequired);

        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (!ResumeExtensions.Contains(extension)) return Result.Fail<ChatResumeModel>(InvalidFormat);
        if (resume.Length == 0) return Result.Fail<ChatResumeModel>(ResumeRequired);
        if (resume.Length > filesConfiguration.MaximumFileSize) return Result.Fail<ChatResumeModel>(ApiResources.MaxSizeFileError);

        var conversation = await chatRepository.GetConversation(conversationId);
        if (conversation is null) return Result.Fail<ChatResumeModel>(ResultError.NotFound(ChatService.ConversationNotFound));
        if (conversation.CandidateSubmittedAt is not null) return Result.Fail<ChatResumeModel>(AlreadyApplied);

        using var content = new MemoryStream();
        await resume.CopyToAsync(content, cancellationToken);
        content.Position = 0;
        var blobName = $"{Guid.NewGuid()}{extension}";
        var upload = await filesContainer.UploadAsync(content, blobName);
        if (!upload) return Result.Fail<ChatResumeModel>(upload.Errors);

        var details = extension == PdfExtension ? await ReadDetails(content.ToArray(), conversationId, cancellationToken) : null;
        var previous = conversation.ResumeFileName;
        conversation.AttachResume(blobName, details, timeProvider.GetLocalNow().DateTime);
        await chatRepository.SaveChangesAsync();
        if (!string.IsNullOrWhiteSpace(previous)) await filesContainer.DeleteFileIfExists(previous);

        return Result.Ok(new ChatResumeModel { FileName = Path.GetFileName(fileName), DetailsRead = details is not null });
    }

    private async Task<string> ReadDetails(byte[] pdf, Guid conversationId, CancellationToken cancellationToken)
    {
        try
        {
            return Describe(await chatModelClient.ReadResume(pdf, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Resume could not be read. ConversationId={ConversationId}", conversationId);
            return null;
        }
    }

    private static string Describe(ChatResumeDetails details)
    {
        if (details is null) return null;
        var skills = string.Join(", ", (details.Skills ?? []).Select(s => Clean(s, MaxFieldLength)).Where(s => s.Length > 0).Take(MaxSkills));
        var lines = new[]
        {
            Line("Full name", Clean(details.FullName, MaxFieldLength)),
            Line("Email", Clean(details.Email, MaxFieldLength)),
            Line("Phone", Clean(details.Phone, MaxFieldLength)),
            Line("City", Clean(details.City, MaxFieldLength)),
            Line("Skills", skills),
            Line("Summary", Clean(details.Summary, MaxSummaryLength))
        }.Where(line => line is not null).ToList();
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    private static string Line(string label, string value) => value.Length == 0 ? null : $"{label}: {value}";

    private static string Clean(string value, int maxLength)
    {
        var text = (value ?? string.Empty).CollapseWhitespace();
        return text.Length > maxLength ? text[..maxLength] : text;
    }
}
