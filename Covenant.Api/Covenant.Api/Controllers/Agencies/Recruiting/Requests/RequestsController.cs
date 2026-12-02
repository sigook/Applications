using Covenant.Api.Authorization;
using Covenant.Api.Utils.Extensions;
using Covenant.Common.Models.Requests.Agencies;
using Covenant.Common.Models.Requests;
using Covenant.Common.Repositories.Requests;
using Covenant.Common.Utils.Extensions;
using Covenant.Core.BL.Interfaces.Agencies;
using Covenant.Core.BL.Interfaces.Requests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Covenant.Api.Controllers.Agencies.Recruiting.Requests;

[Route(RouteName)]
[ApiController]
[Produces("application/json")]
[Authorize(Policy = PolicyConfiguration.Agency)]
[ServiceFilter(typeof(AgencyIdFilter))]
public class RequestsController(IRequestService requestService, IAgencyService agencyService) : ControllerBase
{
    public const string RouteName = "api/agency/recruiting/requests";
    private const string GetByIdRouteName = "GetAgencyRequestById";

    /// <summary>Gets the detail of a request by its identifier.</summary>
    /// <param name="repository">Request repository.</param>
    /// <param name="id">Identifier of the request.</param>
    [HttpGet("{id}", Name = GetByIdRouteName)]
    [ProducesResponseType(typeof(AgencyRequestDetailModel), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById([FromServices] IRequestRepository repository, Guid id) =>
        this.GetByIdResult(await repository.GetRequestDetailForAgency(id));

    /// <summary>Gets everything the request form needs: the catalogs of the company profile and, when a request is given, its detail plus the data that is copied when duplicating it.</summary>
    /// <param name="companyProfileId">Identifier of the company profile. Ignored when <paramref name="requestId"/> is given.</param>
    /// <param name="requestId">Identifier of the request being edited or duplicated.</param>
    [HttpGet("lookup")]
    [ProducesResponseType(typeof(RequestLookupModel), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLookup([FromQuery] Guid companyProfileId, [FromQuery] Guid? requestId) =>
        this.GetByIdResult(await requestService.GetLookup(companyProfileId, requestId));

    /// <summary>Creates a new request for the current agency.</summary>
    /// <param name="model">Request data.</param>
    [HttpPost]
    [ProducesResponseType(typeof(AgencyRequestDetailModel), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Post([FromBody] RequestCreateModel model)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await requestService.CreateRequest(model);
        if (result) return CreatedAtRoute(GetByIdRouteName, new { id = result.Value }, new AgencyRequestDetailModel { Id = result.Value });
        return BadRequest(ModelState.AddErrors(result.Errors));
    }

    /// <summary>Creates a new request out of an existing one. The data of the form is taken from the body; the shift, skills, contact people and job boards are copied from the source request.</summary>
    /// <param name="id">Identifier of the request being duplicated.</param>
    /// <param name="model">Request data, already edited by the user.</param>
    [HttpPost("{id:guid}/Duplicate")]
    [ProducesResponseType(typeof(AgencyRequestDetailModel), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Duplicate([FromRoute] Guid id, [FromBody] RequestCreateModel model)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await requestService.DuplicateRequest(id, model);
        if (result) return CreatedAtRoute(GetByIdRouteName, new { id = result.Value }, new AgencyRequestDetailModel { Id = result.Value });
        return BadRequest(ModelState.AddErrors(result.Errors));
    }

    /// <summary>Updates an existing request.</summary>
    /// <param name="id">Identifier of the request to update.</param>
    /// <param name="model">Updated request data.</param>
    [HttpPut("{id}")]
    [ProducesResponseType(typeof(AgencyRequestDetailModel), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Put([FromRoute] Guid id, [FromBody] RequestCreateModel model)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await requestService.UpdateRequest(id, model);
        if (result) return CreatedAtRoute(GetByIdRouteName, new { id }, new AgencyRequestDetailModel { Id = id });
        return BadRequest(ModelState.AddErrors(result.Errors));
    }

    /// <summary>Saves the reviewed data of a request created by a company and approves it, publishing it to workers and the website.</summary>
    /// <param name="id">Identifier of the request pending review.</param>
    /// <param name="model">Request data completed by the agency.</param>
    [HttpPut("{id:guid}/Approve")]
    [Authorize(Policy = PolicyConfiguration.Recruiting)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Approve([FromRoute] Guid id, [FromBody] RequestCreateModel model)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await requestService.ApproveRequest(id, model);
        if (!result) return result.IsNotFound ? NotFound() : BadRequest(ModelState.AddErrors(result.Errors));
        return Ok();
    }

    /// <summary>Toggles the ASAP flag of a request.</summary>
    /// <param name="id">Identifier of the request.</param>
    [HttpPut("{id:guid}/IsAsap")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> IsAsap([FromRoute] Guid id)
    {
        var result = await requestService.UpdateIsAsap(id);
        if (!result) return BadRequest(ModelState.AddErrors(result.Errors));
        return Ok();
    }

    /// <summary>Bulk-updates the ASAP flag of multiple requests.</summary>
    /// <param name="requestsQuickUpdate">Requests and the ASAP value to apply.</param>
    [HttpPut("is-asap")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateIsAsapRequests([FromBody] RequestsQuickUpdate requestsQuickUpdate)
    {
        var result = await requestService.UpdateIsAsapRequests(requestsQuickUpdate);
        if (!result) return BadRequest(ModelState.AddErrors(result.Errors));
        return Ok();
    }

    /// <summary>Increases the requested workers quantity of a request by one.</summary>
    /// <param name="id">Identifier of the request.</param>
    [HttpPut("{id}/IncreaseWorkersQuantityByOne")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> IncreaseWorkersQuantityByOne([FromRoute] Guid id)
    {
        var result = await agencyService.IncreaseWorkersQuantityByOne(id);
        if (!result) return BadRequest(ModelState.AddErrors(result.Errors));
        return Ok();
    }

    /// <summary>Reduces the requested workers quantity of a request by one.</summary>
    /// <param name="id">Identifier of the request.</param>
    [HttpPut("{id}/ReduceWorkersQuantityByOne")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ReduceWorkersQuantityByOne([FromRoute] Guid id)
    {
        var result = await requestService.ReduceWorkerQuantityByOne(id);
        if (!result) return BadRequest(ModelState.AddErrors(result.Errors));
        return Ok();
    }

    /// <summary>Cancels a request.</summary>
    /// <param name="id">Identifier of the request to cancel.</param>
    /// <param name="model">Cancellation detail.</param>
    [HttpPut("{id}/Cancel")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Cancel([FromRoute] Guid id, [FromBody] RequestCancellationDetailModel model)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await requestService.CancelRequest(id, model);
        if (!result) return BadRequest(ModelState.AddErrors(result.Errors));
        return Ok();
    }

    /// <summary>Cancels multiple requests in bulk.</summary>
    /// <param name="model">Bulk cancellation data.</param>
    [HttpPut("bulk-cancel")]
    [ProducesResponseType(typeof(BulkRequestCancellationResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> BulkCancel([FromBody] BulkRequestCancellation model)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await requestService.BulkCancelRequests(model);
        if (!result) return BadRequest(ModelState.AddErrors(result.Errors));
        return Ok(result.Value);
    }

    /// <summary>Replaces the recruiters of multiple requests in bulk. An empty recruiter list unassigns every recruiter.</summary>
    /// <param name="model">Bulk recruiter update data.</param>
    [HttpPut("bulk-recruiters")]
    [Authorize(Policy = PolicyConfiguration.Admin)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> BulkRecruiters([FromBody] BulkRequestRecruiters model)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await requestService.BulkUpdateRecruiters(model);
        if (!result) return BadRequest(ModelState.AddErrors(result.Errors));
        return Ok();
    }

    /// <summary>Reopens a previously closed request.</summary>
    /// <param name="id">Identifier of the request to open.</param>
    [HttpPut("{id:guid}/Open")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Open([FromRoute] Guid id)
    {
        var result = await requestService.OpenRequest(id, User.GetNickname());
        if (!result) return BadRequest(ModelState.AddErrors(result.Errors));
        return Ok();
    }

    /// <summary>Gets the job boards where the specified request is published.</summary>
    /// <param name="id">Identifier of the request.</param>
    [HttpGet("{id:guid}/sources")]
    [ProducesResponseType(typeof(IEnumerable<RequestSourceDetailModel>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSources([FromRoute] Guid id)
    {
        var result = await requestService.GetRequestSources(id);
        if (!result) return BadRequest(ModelState.AddErrors(result.Errors));
        return Ok(result.Value);
    }

    /// <summary>Replaces the full set of job boards where the specified request is published.</summary>
    /// <param name="id">Identifier of the request.</param>
    /// <param name="sources">Job boards to publish on. PublishedAt and ExternalUrl are optional per item.</param>
    [HttpPut("{id:guid}/sources")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SetSources([FromRoute] Guid id, [FromBody] IEnumerable<CreateRequestSourceModel> sources)
    {
        var result = await requestService.SetRequestSources(id, sources);
        if (!result) return BadRequest(ModelState.AddErrors(result.Errors));
        return Ok();
    }

    /// <summary>Queues a job that invites the workers and candidates of the request city whose skills match its job title or job position, and notifies the recruitment team on Teams when it finishes.</summary>
    /// <param name="invitationService">Request invitation service.</param>
    /// <param name="id">Identifier of the request.</param>
    [HttpPost("{id:guid}/SendInvitation")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SendInvitation([FromServices] IRequestInvitationService invitationService, [FromRoute] Guid id)
    {
        var result = await invitationService.Queue(id, []);
        if (!result) return BadRequest(ModelState.AddErrors(result.Errors));
        return Ok();
    }
}
