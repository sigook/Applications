using Covenant.Api.Authorization;
using Covenant.Core.BL.Interfaces.Accounting.Invoices;
using Covenant.Core.BL.Interfaces.Agencies;
using Covenant.Core.BL.Interfaces.Chats;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Covenant.Api.Controllers.Shared.Jobs;

[ApiController]
[Authorize(Policy = PolicyConfiguration.Jobs)]
[Route(RouteName)]
public class ScheduleTasksController(IAgencyService agencyService, IInvoiceService invoiceService, IChatRetentionService chatRetentionService) : ControllerBase
{
    public const string RouteName = "api/jobs/scheduletasks";

    /// <summary>
    /// Triggers notifications for workers whose social insurance documents have expired.
    /// </summary>
    [HttpPost("NotificationSinExpiration")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> NotificationSinExpiration()
    {
        await agencyService.NotifySinsExpired();
        return Ok();
    }

    /// <summary>
    /// Triggers notifications for workers whose licenses are about to expire.
    /// </summary>
    [HttpPost("WarnLicensesExpiration")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> WarnLicensesExpiration()
    {
        await agencyService.NotifyLicensesExpired();
        return Ok();
    }

    /// <summary>
    /// Marks pending invoices whose payment term has expired as Due. Returns the number of invoices updated.
    /// </summary>
    [HttpPost("MarkOverdueInvoices")]
    [ProducesResponseType(typeof(int), StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkOverdueInvoices() =>
        Ok(await invoiceService.MarkOverdueInvoices());

    /// <summary>
    /// Deletes website assistant conversations past their retention period, with the resumes that never became a candidate application. Returns the number of conversations deleted.
    /// </summary>
    [HttpPost("DeleteExpiredChats")]
    [ProducesResponseType(typeof(int), StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteExpiredChats() =>
        Ok(await chatRetentionService.DeleteExpiredConversations());
}
