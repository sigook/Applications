using Covenant.Common.Functionals;
using Covenant.Common.Models.Chats;

namespace Covenant.Core.BL.Interfaces.Chats;

public interface IChatResumeService
{
    Task<Result<ChatResumeModel>> UploadResume(Guid conversationId, Stream resume, string fileName, CancellationToken cancellationToken);
}
