using HrmsH.Application;
using HrmsH.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

// Optional per-computer overrides next to appsettings.json (git-ignored via appsettings.*.local.json), for machines
// where user-secrets are not an option. Environment variables and command-line arguments still win.
builder.Configuration.AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.local.json", optional: true, reloadOnChange: true);
builder.Configuration.AddEnvironmentVariables();
builder.Configuration.AddCommandLine(args);

builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
{
    // Requests that cannot be read (missing field, text where a number belongs) answer like every other error.
    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = context.ModelState.Where(e => e.Value!.Errors.Count > 0).ToDictionary(
            e => e.Key.Split('.')[^1],
            e => e.Value!.Errors.Select(x => HrmsH.Application.Common.Localization.Tr.T(
                x.ErrorMessage.EndsWith("field is required.", StringComparison.Ordinal) ? "This field is required." : "This value is not valid.")).ToArray());
        return new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(HrmsH.Api.Models.ApiResponse<object>.Fail("Validation failed.", errors));
    };
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new() { Title = "HRMSH API", Version = "v1" });

    var securityScheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "JWT Authorization header using the Bearer scheme."
    };

    options.AddSecurityDefinition("Bearer", securityScheme);
});

builder.Services.AddHttpContextAccessor();

// Performance: gzip/brotli compression for JSON responses.
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
});

// Security: throttle login attempts per client IP (on top of Identity lockout).
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", httpContext =>
        System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

builder.Services.AddHealthChecks();

builder.Services.AddHostedService<HrmsH.Api.Services.AppointmentReminderWorker>();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddScoped<HrmsH.Application.Common.Interfaces.ICurrentUserService, HrmsH.Api.Services.CurrentUserService>();
builder.Services.AddScoped<HrmsH.Application.Common.Interfaces.IFacilityContextService, HrmsH.Api.Services.FacilityContextService>();
builder.Services.AddScoped<HrmsH.Application.Common.Interfaces.IFacilityAccessService, HrmsH.Api.Services.FacilityAccessService>();

builder.Services
    .AddIdentity<HrmsH.Infrastructure.Persistence.ApplicationUser, HrmsH.Infrastructure.Persistence.ApplicationRole>(options =>
    {
        options.User.RequireUniqueEmail = true;

        options.Password.RequiredLength = 8;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<HrmsH.Infrastructure.Persistence.HrmsDbContext>()
    .AddDefaultTokenProviders();

// Password-reset links (and other e-mailed tokens) are valid for two hours.
builder.Services.Configure<Microsoft.AspNetCore.Identity.DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(2));
builder.Services.AddMemoryCache();
builder.Services.AddScoped<HrmsH.Api.Auth.SessionValidator>();

builder.Services.ConfigureApplicationCookie(options =>
{
    // For APIs, return 401/403 instead of redirecting to /Account/Login
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

builder.Services.AddScoped<HrmsH.Api.Auth.JwtTokenService>();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:4200"];

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// Appended to the configuration errors below. User-secrets are read only when the environment
// is Development, so a missing secret is usually a launch without ASPNETCORE_ENVIRONMENT=Development.
string ConfigHint()
{
    var secretsId = System.Reflection.CustomAttributeExtensions
        .GetCustomAttribute<Microsoft.Extensions.Configuration.UserSecrets.UserSecretsIdAttribute>(typeof(Program).Assembly)
        ?.UserSecretsId;
    var secretsPath = secretsId is null
        ? null
        : Microsoft.Extensions.Configuration.UserSecrets.PathHelper.GetSecretsPathFromSecretsId(secretsId);
    var secretsLoaded = builder.Configuration.Sources
        .OfType<Microsoft.Extensions.Configuration.Json.JsonConfigurationSource>()
        .Any(s => string.Equals(s.Path, "secrets.json", StringComparison.OrdinalIgnoreCase));
    var fileState = secretsPath is not null && System.IO.File.Exists(secretsPath) ? "found" : "missing";
    return $" [Environment: {builder.Environment.EnvironmentName}; user-secrets file {fileState}: {secretsPath ?? "(no UserSecretsId)"}; " +
           $"user-secrets loaded: {(secretsLoaded ? "yes" : "no, they are read only when ASPNETCORE_ENVIRONMENT=Development")}]";
}

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"];
if (string.IsNullOrWhiteSpace(jwtKey) ||
    jwtKey.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase) ||
    System.Text.Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException(
        "Jwt:Key must be configured (user-secrets or environment variable Jwt__Key) and be at least 32 bytes long." + ConfigHint());
}

if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("DefaultConnection")))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection must be configured (user-secrets or environment variable ConnectionStrings__DefaultConnection)." + ConfigHint());
}
var jwtIssuer = jwtSection["Issuer"];
var jwtAudience = jwtSection["Audience"];

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                System.Text.Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        // A token carrying a session key is accepted only while that session is open (sign-out and revocation end it).
        options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var sid = context.Principal?.FindFirst(HrmsH.Api.Auth.SessionValidator.ClaimType)?.Value;
                if (sid is null) return;   // tokens issued before sessions existed run out on their own
                var validator = context.HttpContext.RequestServices.GetRequiredService<HrmsH.Api.Auth.SessionValidator>();
                if (!await validator.IsActiveAsync(sid, context.HttpContext.RequestAborted))
                    context.Fail("The session has ended.");
            }
        };
    });

// Permission matrix: administrators can allow or deny a role per module and action on top of the roles in [Authorize].
builder.Services.AddAuthorization();
builder.Services.AddSingleton<HrmsH.Application.Administration.Permissions.IPermissionCatalog, HrmsH.Api.Authorization.PermissionCatalog>();
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, HrmsH.Api.Authorization.PermissionMatrixAuthorizationHandler>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

await HrmsH.Infrastructure.Identity.IdentitySeeder.SeedAsync(app.Services);

// Demo data for local testing: dotnet run --project src/HrmsH.Api -- --seed-demo  (fills an empty hospital, then exits)
if (args.Contains("--seed-demo"))
{
    await HrmsH.Infrastructure.Demo.DemoDataSeeder.SeedAsync(app.Services);
    return;
}

// Online demo: an empty database gets invented patients on the first start.
if (app.Configuration.GetValue<bool>("Seed:Demo"))
{
    await HrmsH.Infrastructure.Demo.DemoDataSeeder.SeedAsync(app.Services);
}

app.UseMiddleware<HrmsH.Api.Middlewares.SecurityHeadersMiddleware>();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseResponseCompression();

app.UseHttpsRedirection();

// When the built Angular app is published into wwwroot, the same site serves it (see publish-demo.ps1).
// index.html is always re-checked, so an update shows up at once; the other files carry a hash in their name.
var pageFiles = new StaticFileOptions
{
    OnPrepareResponse = c =>
    {
        if (c.File.Name == "index.html") c.Context.Response.Headers.CacheControl = "no-cache";
    }
};
app.UseDefaultFiles();
app.UseStaticFiles(pageFiles);

app.UseCors("AllowFrontend");

// Language of server-built texts (dashboards, messages, documents) from the Accept-Language header:
// Albanian by default, English second. Only the UI culture changes; number/date parsing stays invariant-style (en-US).
var uiCultures = HrmsH.Application.Common.Localization.Tr.SupportedLanguages
    .Select(l => new System.Globalization.CultureInfo(l)).ToList();
app.UseRequestLocalization(new Microsoft.AspNetCore.Builder.RequestLocalizationOptions
{
    DefaultRequestCulture = new Microsoft.AspNetCore.Localization.RequestCulture(
        culture: "en-US", uiCulture: HrmsH.Application.Common.Localization.Tr.DefaultLanguage),
    SupportedCultures = [new System.Globalization.CultureInfo("en-US")],
    SupportedUICultures = uiCultures,
    RequestCultureProviders = [new Microsoft.AspNetCore.Localization.AcceptLanguageHeaderRequestCultureProvider()],
});

app.UseMiddleware<HrmsH.Api.Middlewares.ExceptionHandlingMiddleware>();

app.UseAuthentication();
app.UseMiddleware<HrmsH.Api.Middlewares.FacilityContextMiddleware>();
app.UseMiddleware<HrmsH.Api.Middlewares.PortalActingPatientMiddleware>();

app.UseAuthorization();
app.UseMiddleware<HrmsH.Api.Middlewares.HospitalModuleMiddleware>();

app.UseRateLimiter();

app.MapControllers();
app.MapHealthChecks("/health");

// Every other address is a page of the Angular app; an unknown API address stays a 404.
app.Map("/api/{**rest}", () => Results.NotFound());
if (app.Environment.WebRootFileProvider.GetFileInfo("index.html").Exists)
{
    app.MapFallbackToFile("index.html", pageFiles);
}

app.Run();
