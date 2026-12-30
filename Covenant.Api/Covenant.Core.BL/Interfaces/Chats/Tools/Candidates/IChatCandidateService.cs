using Covenant.Common.Functionals;
using Covenant.Common.Models.Chats;

namespace Covenant.Core.BL.Interfaces.Chats.Tools.Candidates;

public interface IChatCandidateService
{
    Task<ChatJobSearchResult> SearchOpenJobs(string province, string jobTitle);
    Task<Result> Submit(ChatCandidateModel model, string resumeFileName);
}
