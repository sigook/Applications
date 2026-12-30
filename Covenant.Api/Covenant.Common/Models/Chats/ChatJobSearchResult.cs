using Covenant.Common.Models.Website;

namespace Covenant.Common.Models.Chats;

public record ChatJobSearchResult(IReadOnlyList<JobViewModel> Jobs, int Total, IReadOnlyList<ChatProvinceJobs> OpenByProvince);
