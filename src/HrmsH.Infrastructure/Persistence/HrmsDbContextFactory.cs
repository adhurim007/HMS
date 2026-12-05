using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HrmsH.Infrastructure.Persistence;

/// <summary>
/// Used only by the EF Core tools (<c>dotnet ef migrations …</c> / <c>database update</c>). It reads the same
/// connection string as the API instead of a hard-coded server, so the tools work on every computer:
/// <list type="number">
///   <item><c>--connection "…"</c> passed to <c>dotnet ef</c> (handled by the tools themselves);</item>
///   <item>the environment variable <c>ConnectionStrings__DefaultConnection</c>;</item>
///   <item>the API's user-secrets (<c>dotnet user-secrets set "ConnectionStrings:DefaultConnection" "…" --project src/HrmsH.Api</c>).</item>
/// </list>
/// </summary>
public sealed class HrmsDbContextFactory : IDesignTimeDbContextFactory<HrmsDbContext>
{
    /// <summary>UserSecretsId of HrmsH.Api (see HrmsH.Api.csproj).</summary>
    private const string ApiUserSecretsId = "57003967-02e1-4256-837c-fd2ea1d13569";

    public HrmsDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString)) connectionString = FromUserSecrets();
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "No connection string for the EF tools. Set it once with " +
                "dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"Server=...;Database=HRMSH;...\" --project src/HrmsH.Api, " +
                "or pass --connection \"...\" to dotnet ef.");

        var optionsBuilder = new DbContextOptionsBuilder<HrmsDbContext>();
        optionsBuilder.UseSqlServer(connectionString);
        return new HrmsDbContext(optionsBuilder.Options);
    }

    private static string? FromUserSecrets()
    {
        var root = OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".microsoft", "usersecrets");
        var file = OperatingSystem.IsWindows()
            ? Path.Combine(root, "Microsoft", "UserSecrets", ApiUserSecretsId, "secrets.json")
            : Path.Combine(root, ApiUserSecretsId, "secrets.json");
        if (!File.Exists(file)) return null;

        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var json = doc.RootElement;
        // `dotnet user-secrets set` writes flat keys ("ConnectionStrings:DefaultConnection"); hand-edited files may nest them.
        if (json.TryGetProperty("ConnectionStrings:DefaultConnection", out var flat)) return flat.GetString();
        if (json.TryGetProperty("ConnectionStrings", out var section) && section.ValueKind == JsonValueKind.Object &&
            section.TryGetProperty("DefaultConnection", out var nested)) return nested.GetString();
        return null;
    }
}
