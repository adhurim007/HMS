using HrmsH.Api.Models;
using HrmsH.Application.Organization.Hospitals;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>
/// The signed-in administrator's hospital settings (identity, legal numbers, contacts, bank, logo and document branding).
/// A super admin passes <c>hospitalId</c>; everyone else always gets their own hospital.
/// </summary>
[ApiController]
[Route("api/hospital-settings")]
[Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.HospitalAdmin + "," + SystemRoles.Manager)]
public sealed class HospitalSettingsController : ControllerBase
{
    private readonly IMediator _mediator;

    public HospitalSettingsController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<ApiResponse<HospitalSettingsDto>>> Get([FromQuery] int? hospitalId, CancellationToken ct) =>
        Ok(ApiResponse<HospitalSettingsDto>.Ok(await _mediator.Send(new GetHospitalSettingsQuery(hospitalId), ct)));

    [HttpPut]
    public async Task<ActionResult<ApiResponse<HospitalSettingsDto>>> Update([FromBody] UpdateHospitalSettingsCommand command, CancellationToken ct) =>
        Ok(ApiResponse<HospitalSettingsDto>.Ok(await _mediator.Send(command, ct)));

    [HttpGet("logo")]
    public async Task<IActionResult> GetLogo([FromQuery] int? hospitalId, CancellationToken ct)
    {
        var logo = await _mediator.Send(new GetHospitalLogoQuery(hospitalId), ct);
        if (logo is null) return NoContent();
        Response.Headers.CacheControl = "private, no-cache";
        return File(logo.Content, logo.ContentType);
    }

    [HttpPost("logo")]
    [RequestSizeLimit(UploadHospitalLogoCommandValidator.MaxBytes + 64 * 1024)]
    public async Task<ActionResult<ApiResponse<HospitalSettingsDto>>> UploadLogo([FromQuery] int? hospitalId, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);
        var dto = await _mediator.Send(new UploadHospitalLogoCommand(hospitalId, buffer.ToArray(), file.ContentType), ct);
        return Ok(ApiResponse<HospitalSettingsDto>.Ok(dto));
    }

    [HttpDelete("logo")]
    public async Task<ActionResult<ApiResponse<HospitalSettingsDto>>> DeleteLogo([FromQuery] int? hospitalId, CancellationToken ct) =>
        Ok(ApiResponse<HospitalSettingsDto>.Ok(await _mediator.Send(new DeleteHospitalLogoCommand(hospitalId), ct)));
}
