using HrmsH.Application.Abstractions;
using MediatR;

namespace HrmsH.Application.Common.Behaviors;

/// <summary>
/// Wraps every command (request type name ending in "Command") in a database transaction so that
/// handlers calling SaveChangesAsync several times either commit everything or nothing.
/// Nested commands reuse the outer transaction.
/// </summary>
public sealed class TransactionBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly IHrmsDbContext _db;

    public TransactionBehavior(IHrmsDbContext db)
    {
        _db = db;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (!typeof(TRequest).Name.EndsWith("Command", StringComparison.Ordinal) ||
            _db.Database.CurrentTransaction is not null ||
            _db.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory")
        {
            return await next();
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var response = await next();
        await transaction.CommitAsync(cancellationToken);
        return response;
    }
}
