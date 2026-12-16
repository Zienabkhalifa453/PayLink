using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Billers;
using PayLink.Modules.Reconciliation.Application;
using PayLink.Modules.Reconciliation.Infrastructure;
using PayLink.SharedKernel.Http;
using PayLink.SharedKernel.Results;
using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Reconciliation.Api;

/// <summary>REST endpoints of the Reconciliation module, under /api/reconciliation. Staff only.</summary>
internal static class ReconciliationEndpoints
{
    private const int ListSize = 50;

    public static IEndpointRouteBuilder MapReconciliationEndpoints(this IEndpointRouteBuilder endpoints, string tag)
    {
        var runs = endpoints.MapGroup("/api/reconciliation/runs")
            .WithTags(tag)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Staff));

        runs.MapPost("/", async (StartRunRequest request, IBillerGateway gateway, ReconciliationService service, TimeProvider clock, CancellationToken ct) =>
                {
                    var now = clock.GetUtcNow();
                    if (string.IsNullOrWhiteSpace(request.BillerCode) || request.Date is not { } date)
                    {
                        return Error.Validation("billerCode and date (yyyy-MM-dd) are required.").ToProblem();
                    }

                    if (date > DateOnly.FromDateTime(now.UtcDateTime))
                    {
                        return Error.Validation("A day still to come cannot be reconciled.").ToProblem();
                    }

                    if (!gateway.HasIntegration(request.BillerCode))
                    {
                        return Error.NotFound("BILLER_NOT_FOUND", $"PayLink has no integration for biller '{request.BillerCode}'.").ToProblem();
                    }

                    var run = await service.RunAsync(request.BillerCode.ToLowerInvariant(), date, now, ct);
                    return Results.Created($"/api/reconciliation/runs/{run.Id}", run);
                })
            .WithSummary("Reconcile one biller's day now (US-10.01): the nightly job does the same for yesterday. "
                + "Waiting until reconciliation.file_due_time when the file is not there yet; FILE_MISSING after it.");

        runs.MapGet("/", async (string? billerCode, DateOnly? date, ReconciliationDbContext db, CancellationToken ct) =>
                {
                    var query = db.Runs.AsNoTracking();
                    if (!string.IsNullOrWhiteSpace(billerCode))
                    {
                        query = query.Where(r => r.BillerCode == billerCode);
                    }

                    if (date is not null)
                    {
                        query = query.Where(r => r.BusinessDate == date);
                    }

                    var list = await query
                        .OrderByDescending(r => r.StartedAt)
                        .Take(ListSize)
                        .Select(r => new ReconciliationRunSummary(
                            r.Id, r.BillerCode, r.BusinessDate, r.Status, r.StartedAt, r.FileLines, r.Matched, r.Findings.Count))
                        .ToListAsync(ct);
                    return Results.Ok(list);
                })
            .WithSummary($"The latest {ListSize} runs, newest first, with their counts.");

        runs.MapGet("/{runId:guid}", async (Guid runId, ReconciliationDbContext db, CancellationToken ct) =>
                {
                    var run = await db.Runs.AsNoTracking().Include(r => r.Findings).FirstOrDefaultAsync(r => r.Id == runId, ct);
                    return run is null
                        ? Error.NotFound("RUN_NOT_FOUND", "No reconciliation run has this id.").ToProblem()
                        : Results.Ok(ReconciliationRunView.From(run));
                })
            .WithSummary("One run with everything it found: resolutions and flags for support.");

        return endpoints;
    }
}

public sealed record StartRunRequest(string? BillerCode, DateOnly? Date);
