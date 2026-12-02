using Covenant.Common.Functionals;
using Covenant.Common.Models.Requests;
using Covenant.Common.Models.Requests.Agencies;

namespace Covenant.Core.BL.Interfaces.Requests;

public interface IRequestInvitationService
{
    Task<Result<RequestInvitationPreviewModel>> Preview(Guid requestId, IReadOnlyCollection<Guid> cityIds);
    Task<Result> Queue(Guid requestId, IReadOnlyCollection<Guid> cityIds);
    Task Send(SendInvitationJob job);
}
