using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PayLink.Modules.Fraud.Application;
using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Fraud.Api;

/// <summary>REST endpoints of the Fraud Checks module, under /api/fraud.</summary>
internal static class FraudEndpoints
{
    public static IEndpointRouteBuilder MapFraudEndpoints(this IEndpointRouteBuilder endpoints, string tag)
    {
        var fraud = endpoints.MapGroup("/api/fraud").WithTags(tag);

        fraud.MapGet(
                "/customers/{customerId:guid}/velocity-block",
                async (Guid customerId, IVelocityBlocks blocks, TimeProvider clock, CancellationToken ct) =>
                {
                    var until = await blocks.ActiveUntilAsync(customerId, clock.GetUtcNow(), ct);
                    return Results.Ok(new VelocityBlockView(customerId, until is not null, until));
                })
            .WithSummary("Is the customer's VELOCITY block active, and until when (US-6.02)? Support's MANUAL block is shown by /api/accounts.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Staff));

        return endpoints;
    }
}

/// <param name="BlockedUntil">When payments are allowed again; null when there is no active block.</param>
public sealed record VelocityBlockView(Guid CustomerId, bool Blocked, DateTimeOffset? BlockedUntil);
