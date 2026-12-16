using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PayLink.Modules.Configuration.Application;
using PayLink.SharedKernel.Http;
using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Configuration.Api;

/// <summary>REST endpoints of Configuration, under /api/configuration. Admins only (D-21).</summary>
internal static class ConfigurationEndpoints
{
    public static IEndpointRouteBuilder MapConfigurationEndpoints(this IEndpointRouteBuilder endpoints, string tag)
    {
        var settings = endpoints.MapGroup("/api/configuration")
            .WithTags(tag)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));

        settings.MapGet("/", async (SettingsService service, CancellationToken ct) => Results.Ok(await service.ListAsync(ct)))
            .WithSummary("The fee and limit keys that can change at runtime, with the value in force and its version (US-11.01).");

        settings.MapGet("/{key}", async (string key, SettingsService service, CancellationToken ct) =>
                (await service.GetAsync(key, ct)).ToHttp())
            .WithSummary("One key's value in force and its version.");

        settings.MapGet("/{key}/versions", async (string key, SettingsService service, CancellationToken ct) =>
                (await service.VersionsAsync(key, ct)).ToHttp())
            .WithSummary("Every change of one key, newest first: value, previous value, who, when and why.");

        settings.MapPut("/{key}", async (string key, ChangeSettingRequest request, ClaimsPrincipal user, SettingsService service, CancellationToken ct) =>
                (await service.SetAsync(user.GetUserId(), key, request, ct)).ToHttp())
            .WithSummary("Change a value without a restart (US-11.01): new Quotes and payments use it at once; "
                + "a Quote already issued keeps its fee. 400 CONFIG_INVALID leaves the old value.");

        return endpoints;
    }
}
