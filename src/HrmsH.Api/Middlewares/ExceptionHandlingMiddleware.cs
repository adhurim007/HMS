using FluentValidation;
using HrmsH.Api.Models;
using HrmsH.Application.Common.Exceptions;
using System.Net;
using System.Text.Json;
using static HrmsH.Application.Common.Localization.Tr;

namespace HrmsH.Api.Middlewares;

public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task Invoke(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (ValidationException ex)
        {
            var errors = ex.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(x => T(x.ErrorMessage)).ToArray());

            await WriteError(context, HttpStatusCode.BadRequest, T("Validation failed."), errors);
        }
        catch (NotFoundException ex)
        {
            await WriteError(context, HttpStatusCode.NotFound, T(ex.Message));
        }
        catch (ForbiddenAccessException ex)
        {
            await WriteError(context, HttpStatusCode.Forbidden, T(ex.Message));
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            await WriteError(context, HttpStatusCode.Conflict,
                T("The record was changed by another user. Reload and try again."));
        }
        catch (HrmsH.Application.Clinical.Allergies.AllergyConflictException ex)
        {
            // 409 with the individual warnings, so the screen can list them and ask for a reason.
            await WriteError(context, HttpStatusCode.Conflict, T(ex.Message), new { allergyConflicts = ex.Conflicts, interactions = ex.Interactions });
        }
        catch (InvalidOperationException ex)
        {
            await WriteError(context, HttpStatusCode.Conflict, T(ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception");
            await WriteError(context, HttpStatusCode.InternalServerError, T("An unexpected error occurred."));
        }
    }

    // Same casing as the rest of the API (camelCase); the frontend reads `message` / `errors`.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static async Task WriteError(
        HttpContext context,
        HttpStatusCode statusCode,
        string message,
        object? errors = null)
    {
        context.Response.StatusCode = (int)statusCode;
        context.Response.ContentType = "application/json";

        var payload = ApiResponse<object>.Fail(message, errors);
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }
}

