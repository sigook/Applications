using Covenant.Common.Models.Website;

namespace Covenant.Core.BL.Interfaces.Requests;

public interface IJobSearchService
{
    Task<IReadOnlyList<JobViewModel>> Search(JobSearchModel model);
}
