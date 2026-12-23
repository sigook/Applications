using Covenant.Common.Models.Chats;

namespace Covenant.Core.BL.Interfaces.Chats.Tools.Companies;

public interface IChatCompanyRequestService
{
    Task<ChatCompanyRequestResult> TryCreateRequest(CompanyLeadModel lead, Guid conversationId);
}
