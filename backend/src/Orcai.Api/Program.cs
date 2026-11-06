using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Azure.Core;
using Azure.Identity;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Orcai.Application;
using Orcai.Api;
using Orcai.Domain;
using Orcai.Infrastructure;
using Orcai.Api.Utils;

PdfSharp.Fonts.GlobalFontSettings.FontResolver ??= new OrcaiFontResolver();
var builder = WebApplication.CreateBuilder(args);
var key = builder.Configuration["Jwt:Key"] ?? "";
// Built on first use: the configuration is only final after the host is built, and tests replace the provider.
builder.Services.AddSingleton(services =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var dataSourceBuilder = new NpgsqlDataSourceBuilder(configuration.GetConnectionString("Database"));
    if (configuration.GetValue<bool>("Postgres:UseManagedIdentity"))
    {
        dataSourceBuilder.UsePeriodicPasswordProvider(
            async (_, cancellationToken) => (await new DefaultAzureCredential().GetTokenAsync(
                new TokenRequestContext(["https://ossrdbms-aad.database.windows.net/.default"]),
                cancellationToken)).Token,
            TimeSpan.FromMinutes(50),
            TimeSpan.FromMinutes(45));
    }
    return dataSourceBuilder.Build();
});

var issuer = builder.Configuration["Jwt:Issuer"] ?? "Orcai";
var audience = builder.Configuration["Jwt:Audience"] ?? "Orcai.Web";
builder.Services.AddOrcaiServices();
builder.Services.AddOrcaiCache(builder.Configuration);
builder.Services.AddScoped<ITokenIssuer, JwtTokenIssuer>();
builder.Services.AddScoped<IQuoteDocumentRenderer, QuoteDocumentRenderer>();
builder.Services.AddDbContext<OrcaiDbContext>((services, o) => o.UseNpgsql(services.GetRequiredService<NpgsqlDataSource>()));
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210_000);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new()
    {
        ValidateIssuer = true,
        ValidIssuer = issuer,
        ValidateAudience = true,
        ValidAudience = audience,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ClockSkew = TimeSpan.FromSeconds(30)
    };
});
builder.Services.AddAuthorization(o => o.AddPolicy("Admin", p => p.RequireClaim("admin", "true")));
builder.Services.AddHttpClient<IAiClient, OpenAiClient>(c => c.Timeout = TimeSpan.FromSeconds(90));
builder.Services.AddHttpClient<IWhatsAppClient, MetaWhatsAppClient>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddSingleton<ITokenProtector, AesTokenProtector>();
if (builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(builder.Configuration["Email:Host"])) builder.Services.AddSingleton<IEmailSender, LogEmailSender>();
else builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddSingleton<IIntegrationSettings, IntegrationSettings>();
builder.Services.AddHostedService<AgentWorker>();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<BusinessExceptionHandler>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks().AddDbContextCheck<OrcaiDbContext>();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("public", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // Rendering a PDF costs far more than reading a quote.
    o.AddPolicy("public-document", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(builder.Configuration["Frontend:Origin"] ?? "http://localhost:5173").AllowAnyHeader().AllowAnyMethod()));
var app = builder.Build();
key = app.Configuration["Jwt:Key"] ?? "";
if (Encoding.UTF8.GetByteCount(key) < 32) throw new InvalidOperationException("Configure Jwt:Key com pelo menos 32 bytes aleatórios.");
app.UseExceptionHandler();
app.UseTrustedProxy();
if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing")) app.UseHsts();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (context, next) =>
{
    if (Guid.TryParse(context.User.FindFirstValue(JwtRegisteredClaimNames.Sub), out var owner))
    {
        var tenants = context.RequestServices.GetRequiredService<ITenantService>();
        var access = await tenants.Access(owner, context.RequestAborted);
        // Access tokens live for 30 minutes; a block has to take effect on the next request.
        if (access.Blocked)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
        context.RequestServices.GetRequiredService<CurrentTenant>().BusinessId = access.BusinessId;
    }
    await next(context);
});
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }));
app.MapHealthChecks("/health/ready");

app.MapAccounts();
app.MapAuthSecurity();
if (args.Contains("--migrate"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<OrcaiDbContext>().Database.MigrateAsync();
    return;
}
app.MapCatalog();
app.MapQuotes();
app.MapPublicQuotes();
app.MapCharges();
app.MapDashboard();
app.MapQuotePdf();
app.MapCrm();
app.MapAgenda();
app.MapConversations();
app.MapAppNotifications();
app.MapAiPlans();
app.Run();

public partial class Program { }
