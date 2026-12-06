using HrmsH.Api.Models;
using HrmsH.Application.Abstractions;
using HrmsH.Domain.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Reception,Doctor,Nurse,Manager,Laboratory")]
public sealed class DiagnosticsController : ControllerBase
{
    private readonly IHrmsDbContext _db;

    public DiagnosticsController(IHrmsDbContext db)
    {
        _db = db;
    }

    public sealed class DiagnosticTestDto
    {
        public int Id { get; init; }
        public string Code { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public DiagnosticType Type { get; init; }
        public decimal Price { get; init; }
        public bool IsActive { get; init; }
        /// <summary>Specimen / tube ("Gjak", "Urinë", "Serum"…); tests sharing it go in one tube. Null means "Gjak".</summary>
        public string? SampleType { get; init; }
        /// <summary>Numeric results at or below / at or above these are critical and alert the ordering doctor.</summary>
        public decimal? CriticalLow { get; init; }
        public decimal? CriticalHigh { get; init; }
    }

    [HttpGet("tests")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Reception,Doctor,Nurse,Manager,Laboratory")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DiagnosticTestDto>>>> GetTests(
        [FromQuery] DiagnosticType? type = null,
        [FromQuery] bool? isActive = true)
    {
        var q = _db.DiagnosticTests.AsNoTracking().AsQueryable();
        if (type.HasValue) q = q.Where(x => x.Type == type.Value);
        if (isActive.HasValue) q = q.Where(x => x.IsActive == isActive.Value);
        var list = await q
            .OrderBy(x => x.Type)
            .ThenBy(x => x.Name)
            .Select(x => new DiagnosticTestDto
            {
                Id = x.Id,
                Code = x.Code,
                Name = x.Name,
                Type = x.Type,
                Price = x.Price,
                IsActive = x.IsActive,
                SampleType = x.SampleType,
                CriticalLow = x.CriticalLow,
                CriticalHigh = x.CriticalHigh
            })
            .ToListAsync();
        return Ok(ApiResponse<IReadOnlyList<DiagnosticTestDto>>.Ok(list));
    }

    public sealed class UpsertDiagnosticTestRequest
    {
        public int? Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public DiagnosticType Type { get; set; }
        public decimal Price { get; set; }
        public bool IsActive { get; set; } = true;
        public string? SampleType { get; set; }
        public decimal? CriticalLow { get; set; }
        public decimal? CriticalHigh { get; set; }
    }

    [HttpPost("tests")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Laboratory")]
    public async Task<ActionResult<ApiResponse<DiagnosticTestDto>>> UpsertTest([FromBody] UpsertDiagnosticTestRequest request)
    {
        DiagnosticTest entity;
        if (request.Id.HasValue && request.Id.Value > 0)
        {
            entity = await _db.DiagnosticTests.FirstOrDefaultAsync(x => x.Id == request.Id.Value)
                ?? throw new InvalidOperationException("Diagnostic test not found.");
        }
        else
        {
            entity = new DiagnosticTest();
            _db.DiagnosticTests.Add(entity);
        }

        entity.Code = request.Code.Trim();
        entity.Name = request.Name.Trim();
        entity.Type = request.Type;
        entity.Price = request.Price;
        entity.IsActive = request.IsActive;
        if (request.CriticalLow is { } lo && request.CriticalHigh is { } hi && lo >= hi)
            throw new InvalidOperationException("The low critical limit must be below the high one.");
        entity.CriticalLow = request.CriticalLow;
        entity.CriticalHigh = request.CriticalHigh;
        entity.SampleType = string.IsNullOrWhiteSpace(request.SampleType) ? null : request.SampleType.Trim()[..Math.Min(request.SampleType.Trim().Length, 100)];
        await _db.SaveChangesAsync();

        return Ok(ApiResponse<DiagnosticTestDto>.Ok(new DiagnosticTestDto
        {
            Id = entity.Id,
            Code = entity.Code,
            Name = entity.Name,
            Type = entity.Type,
            Price = entity.Price,
            IsActive = entity.IsActive,
            SampleType = entity.SampleType,
            CriticalLow = entity.CriticalLow,
            CriticalHigh = entity.CriticalHigh
        }));
    }
}
