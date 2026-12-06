using HrmsH.Api.Models;
using HrmsH.Application.Billing.Expenses;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HrmsH.Api.Controllers;

/// <summary>Expenses and their categories, the daily finance close and the accounting export.</summary>
[ApiController]
[Route("api/expenses")]
[Authorize(Roles = "SuperAdmin,HospitalAdmin,Manager,Finance")]
public sealed class ExpensesController : ControllerBase
{
    private readonly IMediator _mediator;

    public ExpensesController(IMediator mediator) => _mediator = mediator;

    [HttpGet]
    public async Task<ActionResult<ApiResponse<ExpenseListDto>>> List(
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? categoryId, [FromQuery] bool? paid,
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default) =>
        Ok(ApiResponse<ExpenseListDto>.Ok(await _mediator.Send(new GetExpensesQuery(from, to, categoryId, paid, search, page, pageSize), ct)));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<ExpenseDto>>> Create([FromBody] SaveExpenseCommand body, CancellationToken ct) =>
        Ok(ApiResponse<ExpenseDto>.Ok(await _mediator.Send(body with { Id = null }, ct)));

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ApiResponse<ExpenseDto>>> Update(int id, [FromBody] SaveExpenseCommand body, CancellationToken ct) =>
        Ok(ApiResponse<ExpenseDto>.Ok(await _mediator.Send(body with { Id = id, PayNow = false }, ct)));

    public sealed record PayRequest(string? PaymentMethod, string? PaymentReference);

    [HttpPost("{id:int}/pay")]
    public async Task<ActionResult<ApiResponse<object>>> Pay(int id, [FromBody] PayRequest body, CancellationToken ct)
    {
        await _mediator.Send(new PayExpenseCommand(id, body.PaymentMethod, body.PaymentReference), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpDelete("{id:int}")]
    public async Task<ActionResult<ApiResponse<object>>> Delete(int id, CancellationToken ct)
    {
        await _mediator.Send(new DeleteExpenseCommand(id), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpGet("categories")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ExpenseCategoryDto>>>> Categories([FromQuery] bool activeOnly = false, CancellationToken ct = default)
    {
        await _mediator.Send(new EnsureDefaultExpenseCategoriesCommand(), ct);
        return Ok(ApiResponse<IReadOnlyList<ExpenseCategoryDto>>.Ok(await _mediator.Send(new GetExpenseCategoriesQuery(activeOnly), ct)));
    }

    [HttpPost("categories")]
    public async Task<ActionResult<ApiResponse<int>>> CreateCategory([FromBody] UpsertExpenseCategoryCommand body, CancellationToken ct) =>
        Ok(ApiResponse<int>.Ok(await _mediator.Send(body with { Id = null }, ct)));

    [HttpPut("categories/{id:int}")]
    public async Task<ActionResult<ApiResponse<int>>> UpdateCategory(int id, [FromBody] UpsertExpenseCategoryCommand body, CancellationToken ct) =>
        Ok(ApiResponse<int>.Ok(await _mediator.Send(body with { Id = id }, ct)));

    [HttpGet("daily-close")]
    public async Task<ActionResult<ApiResponse<DailyCloseDto>>> DailyClose([FromQuery] DateOnly? date, CancellationToken ct) =>
        Ok(ApiResponse<DailyCloseDto>.Ok(await _mediator.Send(new GetDailyCloseQuery(date), ct)));

    public sealed record CloseRequest(DateOnly Date, string? Note);

    [HttpPost("daily-close")]
    public async Task<ActionResult<ApiResponse<DailyCloseDto>>> Close([FromBody] CloseRequest body, CancellationToken ct) =>
        Ok(ApiResponse<DailyCloseDto>.Ok(await _mediator.Send(new CloseDayCommand(body.Date, body.Note), ct)));

    [HttpPost("daily-close/reopen")]
    [Authorize(Roles = "SuperAdmin,HospitalAdmin")]
    public async Task<ActionResult<ApiResponse<object>>> Reopen([FromBody] CloseRequest body, CancellationToken ct)
    {
        await _mediator.Send(new ReopenDayCommand(body.Date), ct);
        return Ok(ApiResponse<object>.Ok(new { }));
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct)
    {
        var file = await _mediator.Send(new GetAccountingExportQuery(from, to), ct);
        return File(file.Content, "text/csv; charset=utf-8", file.FileName);
    }
}
