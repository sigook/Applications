using Covenant.Common.Models.Website;
using Covenant.Common.Repositories.Requests;
using Covenant.Common.Utils.Extensions;
using Covenant.Core.BL.Interfaces.Requests;
using Microsoft.Extensions.Caching.Memory;

namespace Covenant.Core.BL.Services.Requests;

public class JobSearchService(IRequestRepository requestRepository, IMemoryCache memoryCache) : IJobSearchService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(120);

    public async Task<IReadOnlyList<JobViewModel>> Search(JobSearchModel model)
    {
        var jobs = await GetOpenJobs([.. model.Countries ?? []]);
        return [.. jobs
            .Where(j => string.IsNullOrEmpty(model.JobId) || j.NumberId == model.JobId)
            .Where(j => model.Location.MatchesApproximately(j.Location, j.ProvinceCode))
            .Select(j => (Job: j, IsExact: model.JobTitle.MatchesSearch(j.Title, j.NumberId)))
            .Where(m => m.IsExact || model.JobTitle.MatchesApproximately(m.Job.Title, m.Job.NumberId))
            .OrderByDescending(m => m.IsExact)
            .Select(m => m.Job)];
    }

    private Task<IReadOnlyList<JobViewModel>> GetOpenJobs(string[] countries) =>
        memoryCache.GetOrCreateAsync<IReadOnlyList<JobViewModel>>($"open-jobs:{string.Join(',', countries.Order())}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;
            return [.. await requestRepository.GetAvailableRequest(countries)];
        });
}
