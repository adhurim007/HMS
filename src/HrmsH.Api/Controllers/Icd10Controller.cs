using HrmsH.Api.Models;
using HrmsH.Application.Clinical;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>ICD-10 diagnosis catalogue: search for pickers and CSV import of the official list.</summary>
[ApiController]
[Route("api/icd10")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class Icd10Controller : ControllerBase
{
    private readonly IMediator _mediator;

    public Icd10Controller(IMediator mediator) => _mediator = mediator;

    public sealed record ImportRequest(string Csv);

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<Icd10CodeDto>>>> Search([FromQuery] string? q, [FromQuery] int take = 20)
        => Ok(ApiResponse<IReadOnlyList<Icd10CodeDto>>.Ok(await _mediator.Send(new SearchIcd10Query(q, take))));

    /// <summary>Imports codes from CSV text ("CODE;Title[;Local title]" per line).</summary>
    [HttpPost("import")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin")]
    [RequestSizeLimit(6_000_000)]
    public async Task<ActionResult<ApiResponse<Icd10ImportResult>>> Import([FromBody] ImportRequest request)
        => Ok(ApiResponse<Icd10ImportResult>.Ok(await _mediator.Send(new ImportIcd10Command(request.Csv))));
}
