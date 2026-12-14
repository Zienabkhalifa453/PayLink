using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.OpenApi.Models;
using PayLink.Api.Health;
using PayLink.Api.Modules;
using PayLink.SharedKernel.Messaging;
using PayLink.SharedKernel.Security;

var builder = WebApplication.CreateBuilder(args);

// --- Cross-cutting services -------------------------------------------------
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "PayLink API",
        Version = "v1",
        Description = "Bill-payment and wallet backend. Log in with POST /api/accounts/login, then press Authorize and paste the token.",
    });

    var bearer = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" },
    };
    options.AddSecurityDefinition("Bearer", bearer);
    options.AddSecurityRequirement(new OpenApiSecurityRequirement { [bearer] = [] });
});

// Enums travel as text ("Available", "TopUp"), not numbers.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();

builder.Services
    .AddHealthChecks()
    .AddCheck<PostgresHealthCheck>("postgres", tags: ["ready"]);

// One clock for the whole app; tests replace it with a fake to control time
// (daily limits, quote expiry, velocity windows, retry delays).
builder.Services.AddSingleton(TimeProvider.System);

// Bearer tokens with the roles CUSTOMER, AGENT, SUPPORT, ADMIN (D-21).
builder.Services.AddPayLinkAuthentication(builder.Configuration);

// Modules talk through integration events (Phase 2 step 1: in-process; later a broker).
builder.Services.AddInProcessEventBus();

// --- Modules (modular monolith) ---------------------------------------------
builder.Services.AddPayLinkModules(builder.Configuration);

var app = builder.Build();

// --- HTTP pipeline ----------------------------------------------------------
app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI(options => options.DocumentTitle = "PayLink API");

app.UseAuthentication();
app.UseAuthorization();

// Liveness: the process is up (no dependencies checked).
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = HealthResponseWriter.WriteJson,
});

// Readiness: the process can serve traffic (database reachable).
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = HealthResponseWriter.WriteJson,
});

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.MapGet("/api/system/info", () => Results.Ok(new
{
    service = "PayLink API",
    version = typeof(Program).Assembly.GetName().Version?.ToString(),
    environment = app.Environment.EnvironmentName,
    modules = ModuleCatalog.All.Select(m => new { m.Name, m.DisplayName }),
}))
.WithTags("System")
.WithName("GetSystemInfo");

app.MapPayLinkModules();

app.Run();

/// <summary>Exposed so integration tests can start the app with WebApplicationFactory.</summary>
public partial class Program
{
}
