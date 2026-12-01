using HrmsH.Api.Models;
using HrmsH.Application.Reports.Center;
using HrmsH.Domain.Identity;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>
/// Report centre: the catalogue of reports the user may run, each report as JSON (KPIs, chart, table) and the same
/// report as Excel or PDF. Who may run which report is defined in ReportCatalog and checked in the handler.
/// </summary>
[ApiController]
[Route("api/report-center")]
[Authorize(Roles = SystemRoles.AnyStaff)]
public sealed class ReportCenterController : ControllerBase
{
    private readonly IMediator _mediator;

    public ReportCenterController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ReportDefinition>>>> Catalog(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<ReportDefinition>>.Ok(await _mediator.Send(new GetReportCatalogQuery(), ct)));

    /// <param name="key">Report key from the catalogue, e.g. "revenue".</param>
    /// <param name="from">First day, yyyy-MM-dd (local).</param>
    /// <param name="to">Last day, yyyy-MM-dd (local); for "as of" reports the reference day.</param>
    /// <param name="groupBy">One of the report's grouping options.</param>
    [HttpGet("{key}")]
    public async Task<ActionResult<ApiResponse<ReportResult>>> Run(
        string key, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? groupBy, CancellationToken ct) =>
        Ok(ApiResponse<ReportResult>.Ok(await _mediator.Send(new RunReportQuery(key, from, to, groupBy), ct)));

    /// <summary>The report as a file: format=xlsx (Excel) or pdf.</summary>
    [HttpGet("{key}/export")]
    public async Task<IActionResult> Export(
        string key, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? groupBy,
        [FromQuery] string format = "pdf", CancellationToken ct = default)
    {
        var file = await _mediator.Send(new ExportReportQuery(key, from, to, groupBy, format), ct);
        var type = file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)
            ? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
            : "application/pdf";
        return File(file.Content, type, file.FileName);
    }
}
