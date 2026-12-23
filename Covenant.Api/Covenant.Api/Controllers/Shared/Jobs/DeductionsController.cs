using Covenant.Api.Authorization;
using Covenant.Common.Functionals;
using Covenant.Common.Models.Accounting.Deductions;
using Covenant.Core.BL.Interfaces.Accounting.Deductions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Covenant.Api.Controllers.Shared.Jobs;

[ApiController]
[Authorize(Policy = PolicyConfiguration.Jobs)]
[Route(RouteName)]
public class DeductionsController(IDeductionImportService importService) : ControllerBase
{
    public const string RouteName = "api/jobs/deductions";

    /// <summary>
    /// Imports a CPP deduction table from a CRA PDF already stored in the cra-tables container, keeping the last two years.
    /// </summary>
    /// <param name="model">Blob name, pay period and year of the table to import.</param>
    [HttpPost("Cpp/Blob")]
    [ProducesResponseType(typeof(int), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> PostCppBlob([FromBody] ImportCraTableFromBlobModel model) =>
        Import(await importService.ImportCppFromBlob(model));

    /// <summary>
    /// Imports the federal and provincial income tax tables from a CRA PDF already stored in the cra-tables container,
    /// keeping the last two years.
    /// </summary>
    /// <param name="model">Blob name, pay period and year of the table to import.</param>
    [HttpPost("Tax/Blob")]
    [ProducesResponseType(typeof(int), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> PostTaxBlob([FromBody] ImportCraTableFromBlobModel model) =>
        Import(await importService.ImportTaxFromBlob(model));

    /// <summary>
    /// Stores the EI premium rate and the yearly maximums of the year read from a CRA EI PDF already stored in the cra-tables container.
    /// </summary>
    /// <param name="model">Blob name and year of the EI premiums file; the pay period is ignored.</param>
    [HttpPost("Ei/Blob")]
    [ProducesResponseType(typeof(int), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> PostEiBlob([FromBody] ImportCraTableFromBlobModel model) =>
        Import(await importService.ImportEiFromBlob(model));

    private IActionResult Import(Result<int> result) =>
        result ? Ok(result.Value) : BadRequest(result.Errors);
}
