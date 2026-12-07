using HrmsH.Api.Models;
using HrmsH.Application.Patients.Photo;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Patient photo and the printable patient card (module "patients" in the permission matrix).</summary>
[ApiController]
[Route("api/patients/{patientId:int}")]
[Authorize(Roles = HrmsH.Domain.Identity.SystemRoles.AnyStaff)]
public sealed class PatientPhotoController : ControllerBase
{
    private readonly IMediator _mediator;
    public PatientPhotoController(IMediator mediator) => _mediator = mediator;

    [HttpGet("photo")]
    public async Task<IActionResult> Get(int patientId, CancellationToken ct)
    {
        var photo = await _mediator.Send(new GetPatientPhotoQuery(patientId), ct);
        if (photo is null) return NoContent();
        Response.Headers.CacheControl = "private, no-cache";
        return File(photo.Content, photo.ContentType);
    }

    [HttpPost("photo")]
    [RequestSizeLimit(UploadPatientPhotoCommandValidator.MaxBytes + 64 * 1024)]
    public async Task<ActionResult<ApiResponse<object>>> Upload(int patientId, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);
        await _mediator.Send(new UploadPatientPhotoCommand(patientId, buffer.ToArray(), file.ContentType), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpDelete("photo")]
    public async Task<ActionResult<ApiResponse<object>>> Delete(int patientId, CancellationToken ct)
    {
        await _mediator.Send(new DeletePatientPhotoCommand(patientId), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpGet("card")]
    public async Task<IActionResult> Card(int patientId, CancellationToken ct)
    {
        var pdf = await _mediator.Send(new GetPatientCardPdfQuery(patientId), ct);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }
}
