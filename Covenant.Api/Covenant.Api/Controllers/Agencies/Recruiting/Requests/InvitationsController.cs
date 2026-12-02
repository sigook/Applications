using Covenant.Api.Authorization;
using Covenant.Api.Utils.Extensions;
using Covenant.Common.Models.Requests.Agencies;
using Covenant.Common.Utils.Extensions;
using Covenant.Core.BL.Interfaces.Requests;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Covenant.Api.Controllers.Agencies.Recruiting.Requests;

[Route(RouteName)]
[ApiController]
[Produces("application/json")]
[Authorize(Policy = PolicyConfiguration.Agency)]
[ServiceFilter(typeof(AgencyIdFilter))]
public class InvitationsController(IRequestInvitationService invitationService, IValidator<RequestInvitationModel> validator) : ControllerBase
{
    public const string RouteName = "api/agency/recruiting/requests/{requestId:guid}/invitations";

    /// <summary>Lists the workers and candidates that would be invited to the request: they live in one of the given cities and have at least one skill that matches the job title or job position of the request. Sends nothing.</summary>
    /// <param name="requestId">Identifier of the request.</param>
    /// <param name="model">Cities to invite from. Empty means the city of the request.</param>
    [HttpPost("preview")]
    [ProducesResponseType(typeof(RequestInvitationPreviewModel), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Preview([FromRoute] Guid requestId, [FromBody] RequestInvitationModel model)
    {
        var validation = await validator.ValidateAsync(model);
        if (!validation.IsValid) return BadRequest(ModelState.AddErrors(validation.ToResultFailure().Errors));
        var result = await invitationService.Preview(requestId, model.CityIds);
        if (!result) return result.IsNotFound ? NotFound() : BadRequest(ModelState.AddErrors(result.Errors));
        return Ok(result.Value);
    }

    /// <summary>Queues a job that invites the workers and candidates returned by the preview for the same cities, and notifies the recruitment team on Teams when it finishes.</summary>
    /// <param name="requestId">Identifier of the request.</param>
    /// <param name="model">Cities to invite from. Empty means the city of the request.</param>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Post([FromRoute] Guid requestId, [FromBody] RequestInvitationModel model)
    {
        var validation = await validator.ValidateAsync(model);
        if (!validation.IsValid) return BadRequest(ModelState.AddErrors(validation.ToResultFailure().Errors));
        var result = await invitationService.Queue(requestId, model.CityIds);
        if (!result) return result.IsNotFound ? NotFound() : BadRequest(ModelState.AddErrors(result.Errors));
        return Ok();
    }
}
