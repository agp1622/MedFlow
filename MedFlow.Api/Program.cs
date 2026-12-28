using System.Text;
using System.Threading.RateLimiting;
using System.Text.Json.Serialization;
using MedFlow.Api.Localization;
using MedFlow.Api.Middleware;
using MedFlow.Infrastructure;
using MedFlow.Infrastructure.Data;
using MedFlow.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Serilog
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .CreateLogger();
builder.Host.UseSerilog();

// Infrastructure (EF, Identity, Repos)
builder.Services.AddInfrastructure(builder.Configuration);

// Unsafe CORS origins or host filtering fail the startup outside Development
MedFlow.Api.Configuration.HostingConfigValidator.Validate(
    builder.Configuration.GetSection("AllowedOrigins").Get<string[]>(), builder.Configuration["AllowedHosts"], builder.Environment);

// JWT Auth
var jwtSettings = builder.Configuration.GetSection("Jwt");
MedFlow.Api.Configuration.JwtKeyValidator.Validate(jwtSettings["Key"], builder.Environment);
var key = Encoding.UTF8.GetBytes(jwtSettings["Key"]!);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings["Issuer"],
        ValidAudience = jwtSettings["Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(key),
        ClockSkew = TimeSpan.Zero
    };
});

builder.Services.AddAuthorization(options =>
{
    // One policy per permission; the handler checks the caller's clinic role against the permission matrix
    foreach (var permission in Enum.GetValues<MedFlow.Core.Permission>())
        options.AddPolicy(MedFlow.Api.Authorization.HasPermissionAttribute.PolicyPrefix + permission,
            policy => policy.RequireAuthenticatedUser()
                .AddRequirements(new MedFlow.Api.Authorization.PermissionRequirement(permission)));
});
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, MedFlow.Api.Authorization.PermissionAuthorizationHandler>();
builder.Services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, MedFlow.Api.Authorization.TwoFactorRequiredResultHandler>();
builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .ConfigureApiBehaviorOptions(options =>
    {
        // Same ProblemDetails shape and errors as the default 400, with a title in the requested language
        options.InvalidModelStateResponseFactory = context =>
        {
            var problem = new ValidationProblemDetails(context.ModelState)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = Localizer.Get(context.HttpContext, "Error.Validation"),
                Instance = context.HttpContext.Request.Path
            };
            return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
        };
    });
builder.Services.AddEndpointsApiExplorer();

// Swagger with JWT
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "MedFlow API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header. Enter: Bearer {token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
            Array.Empty<string>()
        }
    });
});

// CORS for React client
builder.Services.AddCors(options =>
{
    options.AddPolicy("MedFlowClient", policy =>
        policy.WithOrigins(
            builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? ["http://localhost:5173"])
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials());
});

// Rate limiting (password recovery abuse protection)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Login, registration and Google sign-in: per client IP, so credential stuffing cannot run unthrottled
    // (account lockout only protects accounts that exist). The limit is read per request from configuration.
    options.AddPolicy("auth-login", httpContext =>
    {
        var config = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        return RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = config.GetValue("RateLimiting:AuthLoginPermitLimit", 10),
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });
    options.AddPolicy("messages", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = httpContext.RequestServices.GetRequiredService<IConfiguration>().GetValue("RateLimiting:MessagesPermitLimit", 20),
                Window = TimeSpan.FromMinutes(5),
                QueueLimit = 0
            }));
    options.AddPolicy("forgot-password", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0
            }));
    options.AddPolicy("accept-invitation", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Configuration.GetValue("RateLimiting:AcceptInvitationPermitLimit", 10),
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0
            }));
    options.AddPolicy("staff-invitation", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Configuration.GetValue("RateLimiting:StaffInvitationPermitLimit", 10),
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0
            }));
    options.AddPolicy("intake-public", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Configuration.GetValue("RateLimiting:IntakePermitLimit", 10),
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0
            }));
    options.AddPolicy("appointment-response", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Configuration.GetValue("RateLimiting:AppointmentResponsePermitLimit", 30),
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0
            }));
    options.AddPolicy("two-factor", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Configuration.GetValue("RateLimiting:TwoFactorPermitLimit", 10),
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0
            }));
    options.AddPolicy("waitlist-offer", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Configuration.GetValue("RateLimiting:WaitlistOfferPermitLimit", 30),
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0
            }));
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { error = Localizer.Get(context.HttpContext, "Error.TooManyRequests") }, token);
    };
});

builder.Services.AddSingleton<MedFlow.Api.Services.IGoogleIdTokenValidator, MedFlow.Api.Services.GoogleIdTokenValidator>();
builder.Services.AddScoped<MedFlow.Api.Services.BookingConfirmationService>();
builder.Services.AddScoped<MedFlow.Api.Services.IRefreshTokenService, MedFlow.Api.Services.RefreshTokenService>();
builder.Services.AddScoped<MedFlow.Api.Services.ISampleDataService, MedFlow.Api.Services.SampleDataService>();
builder.Services.AddScoped<MedFlow.Api.Services.IMessagingService, MedFlow.Api.Services.MessagingService>();
builder.Services.AddScoped<MedFlow.Api.Services.IPatientImportService, MedFlow.Api.Services.PatientImportService>();
// Drug knowledge is swappable: register a licensed IDrugKnowledge (RxNorm, a commercial API) here instead of the partial built-in list.
builder.Services.AddSingleton<MedFlow.Core.Interfaces.IDrugKnowledge, MedFlow.Infrastructure.Clinical.BuiltInDrugKnowledge>();
builder.Services.AddScoped<MedFlow.Api.Services.IPrescriptionSafetyService, MedFlow.Api.Services.PrescriptionSafetyService>();
builder.Services.AddSingleton<MedFlow.Api.Services.IAttachmentStorage, MedFlow.Api.Services.LocalAttachmentStorage>();
builder.Services.AddSingleton<MedFlow.Api.Services.BackgroundJobMonitor>();
builder.Services.AddHealthChecks()
    .AddCheck<MedFlow.Api.Services.DatabaseHealthCheck>("database", tags: new[] { "ready" })
    .AddCheck<MedFlow.Api.Services.BackgroundJobsHealthCheck>("background-jobs", tags: new[] { "ready" });
builder.Services.AddHostedService<MedFlow.Api.Services.ReminderBackgroundService>();
builder.Services.AddHostedService<MedFlow.Api.Services.StatusMaintenanceBackgroundService>();

var app = builder.Build();

// Migrate DB on startup (dev convenience; use proper migration pipeline in prod)
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(scope.ServiceProvider);
}

app.UseSerilogRequestLogging();
app.UseSwagger();
app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "MedFlow API v1"));
app.UseHttpsRedirection();
// Patient files must only be reachable through the attachment endpoints (permissions and audit log). Anything left
// under wwwroot/uploads from before they moved is hidden from the static file middleware.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/uploads"))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    await next();
});
app.UseStaticFiles();
app.UseCors("MedFlowClient");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<ErrorHandlingMiddleware>();
// /health: is the process up (liveness). /health/ready: database and background jobs (readiness). Both are public
// and return only check names and states, never exception text or data.
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = MedFlow.Api.Services.HealthResponse.WriteAsync
});
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = c => c.Tags.Contains("ready"),
    ResponseWriter = MedFlow.Api.Services.HealthResponse.WriteAsync
});
app.MapControllers();

app.Run();

// Exposed so integration tests can use WebApplicationFactory<Program>
public partial class Program { }
