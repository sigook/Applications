using Covenant.Common.Functionals;
using Covenant.Common.Models.Chats;
using Covenant.Common.Models.Website;

namespace Covenant.Core.BL.Interfaces.Chats.Tools.Candidates;

public interface IChatCandidateService
{
    Task<IReadOnlyList<JobViewModel>> SearchOpenJobs(string jobTitle, string city);
    Task<Result> Submit(ChatCandidateModel model, string resumeFileName);
}
