using HrmsH.Api.Models;
using HrmsH.Application.Clinical.Favorites;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>A clinician's pinned diagnoses and medicines, frequent-use suggestions, and visit templates.</summary>
[ApiController]
[Route("api/clinical-favorites")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Doctor,Nurse")]
public sealed class ClinicalFavoritesController : ControllerBase
{
    private readonly IMediator _mediator;

    public ClinicalFavoritesController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<ApiResponse<MyFavoritesDto>>> Mine(CancellationToken ct) =>
        Ok(ApiResponse<MyFavoritesDto>.Ok(await _mediator.Send(new GetMyFavoritesQuery(), ct)));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<FavoriteDto>>> Pin([FromBody] PinFavoriteCommand body, CancellationToken ct) =>
        Ok(ApiResponse<FavoriteDto>.Ok(await _mediator.Send(body, ct)));

    [HttpDelete("{id:int}")]
    public async Task<ActionResult<ApiResponse<object>>> Unpin(int id, CancellationToken ct)
    {
        await _mediator.Send(new UnpinFavoriteCommand(id), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpGet("templates")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ClinicalTemplateDto>>>> Templates([FromQuery] bool forPicker = true, CancellationToken ct = default) =>
        Ok(ApiResponse<IReadOnlyList<ClinicalTemplateDto>>.Ok(await _mediator.Send(new GetClinicalTemplatesQuery(forPicker), ct)));

    [HttpPost("templates")]
    public async Task<ActionResult<ApiResponse<int>>> CreateTemplate([FromBody] UpsertClinicalTemplateCommand body, CancellationToken ct) =>
        Ok(ApiResponse<int>.Ok(await _mediator.Send(body with { Id = null }, ct)));

    [HttpPut("templates/{id:int}")]
    public async Task<ActionResult<ApiResponse<int>>> UpdateTemplate(int id, [FromBody] UpsertClinicalTemplateCommand body, CancellationToken ct) =>
        Ok(ApiResponse<int>.Ok(await _mediator.Send(body with { Id = id }, ct)));

    [HttpDelete("templates/{id:int}")]
    public async Task<ActionResult<ApiResponse<object>>> DeleteTemplate(int id, CancellationToken ct)
    {
        await _mediator.Send(new DeleteClinicalTemplateCommand(id), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }
}
