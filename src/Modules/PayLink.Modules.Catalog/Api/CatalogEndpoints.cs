using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PayLink.Modules.Catalog.Application;
using PayLink.SharedKernel.Http;
using PayLink.SharedKernel.Results;
using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Catalog.Api;

/// <summary>REST endpoints of the Biller Catalog, under /api/catalog.</summary>
internal static class CatalogEndpoints
{
    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder endpoints, string tag)
    {
        var catalog = endpoints.MapGroup("/api/catalog").WithTags(tag);

        // --- Everyone logged in ---------------------------------------------------
        catalog.MapGet("/billers", async (bool? includeDisabled, ClaimsPrincipal user, CatalogManager catalogManager, CancellationToken ct) =>
                includeDisabled == true && !user.IsStaff()
                    ? Error.Forbidden().ToProblem()
                    : Results.Ok(await catalogManager.ListAsync(includeDisabled == true, ct)))
            .WithSummary("The billers and services you can pay, with the fields each needs (US-2.03). Staff may add ?includeDisabled=true.")
            .RequireAuthorization();

        catalog.MapGet("/services/{serviceId:guid}", async (Guid serviceId, ClaimsPrincipal user, CatalogManager catalogManager, CancellationToken ct) =>
                (await catalogManager.GetServiceAsync(serviceId, user.IsStaff(), ct)).ToHttp())
            .WithSummary("A service and its input fields (US-2.03). SERVICE_NOT_FOUND if it doesn't exist or is disabled.")
            .RequireAuthorization();

        // --- Admin only -------------------------------------------------------------
        catalog.MapPost("/billers", async (AddBillerRequest request, ClaimsPrincipal user, CatalogManager catalogManager, CancellationToken ct) =>
                {
                    var result = await catalogManager.AddBillerAsync(user.GetUserId(), request, ct);
                    return result.IsSuccess
                        ? Results.Created($"/api/catalog/billers/{result.Value.Code}", result.Value)
                        : result.Error.ToProblem();
                })
            .WithSummary("Add a biller with its services (US-2.01). Audited.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));

        catalog.MapPatch("/billers/{code}", async (string code, UpdateBillerRequest request, ClaimsPrincipal user, CatalogManager catalogManager, CancellationToken ct) =>
                (await catalogManager.UpdateBillerAsync(user.GetUserId(), code, request, ct)).ToHttp())
            .WithSummary("Rename, enable or disable a biller (US-2.02, US-5.04). Audited.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));

        catalog.MapPost("/billers/{code}/services", async (string code, ServiceDefinition request, ClaimsPrincipal user, CatalogManager catalogManager, CancellationToken ct) =>
                {
                    var result = await catalogManager.AddServiceAsync(user.GetUserId(), code, request, ct);
                    return result.IsSuccess
                        ? Results.Created($"/api/catalog/services/{result.Value.Id}", result.Value)
                        : result.Error.ToProblem();
                })
            .WithSummary("Add a service to a biller (US-2.01). Audited.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));

        catalog.MapPatch("/services/{serviceId:guid}", async (Guid serviceId, UpdateServiceRequest request, ClaimsPrincipal user, CatalogManager catalogManager, CancellationToken ct) =>
                (await catalogManager.UpdateServiceAsync(user.GetUserId(), serviceId, request, ct)).ToHttp())
            .WithSummary("Change a service's name, range or enabled flag (US-2.02). New ranges apply to new Quotes only. Audited.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));

        return endpoints;
    }
}
