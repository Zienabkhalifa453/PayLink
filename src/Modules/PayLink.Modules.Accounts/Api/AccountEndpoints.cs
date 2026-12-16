using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using PayLink.Modules.Accounts.Application;
using PayLink.SharedKernel.Http;
using PayLink.SharedKernel.Results;
using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Accounts.Api;

/// <summary>
/// REST endpoints of the Accounts and Wallet module, under /api/accounts.
/// Money-moving requests need an Idempotency-Key header (D-08).
/// </summary>
internal static class AccountEndpoints
{
    public const string IdempotencyHeader = "Idempotency-Key";

    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder endpoints, string tag)
    {
        var accounts = endpoints.MapGroup("/api/accounts").WithTags(tag);

        // --- Anyone -----------------------------------------------------------
        accounts.MapPost("/register", async (RegisterCustomerRequest request, AccountService service, CancellationToken ct) =>
            {
                var result = await service.RegisterCustomerAsync(request, ct);
                return result.IsSuccess
                    ? Results.Created($"/api/accounts/{result.Value.Id}", result.Value)
                    : result.Error.ToProblem();
            })
            .WithSummary("Register as a customer (FR-1): BASIC account and an empty wallet.")
            .AllowAnonymous();

        accounts.MapPost("/login", async (LoginRequest request, AccountService service, CancellationToken ct) =>
                (await service.LoginAsync(request, ct)).ToHttp())
            .WithSummary("Log in with phone and password; returns a bearer token (D-21).")
            .AllowAnonymous();

        // --- The logged-in user -----------------------------------------------
        accounts.MapGet("/me", async (ClaimsPrincipal user, AccountService service, CancellationToken ct) =>
                (await service.GetProfileAsync(user.GetUserId(), ct)).ToHttp())
            .WithSummary("Your own profile.")
            .RequireAuthorization();

        accounts.MapGet("/me/wallet", async (ClaimsPrincipal user, WalletService service, CancellationToken ct) =>
                (await service.GetBalanceAsync(user.GetUserId(), ct)).ToHttp())
            .WithSummary("Your available and held balance (FR-3).")
            .RequireAuthorization();

        accounts.MapGet("/me/history", async (int? take, ClaimsPrincipal user, HistoryService service, CancellationToken ct) =>
                (await service.GetAsync(user.GetUserId(), take ?? 50, ct)).ToHttp())
            .WithSummary("Your payments and top-ups, newest first (US-1.04).")
            .RequireAuthorization();

        accounts.MapGet("/{userId:guid}/history", async (Guid userId, int? take, ClaimsPrincipal user, HistoryService service, CancellationToken ct) =>
                user.CanSee(userId) ? (await service.GetAsync(userId, take ?? 50, ct)).ToHttp() : Error.Forbidden().ToProblem())
            .WithSummary("A user's payments and top-ups, newest first: the user, support or admin only (US-1.04).")
            .RequireAuthorization();

        accounts.MapGet("/{userId:guid}/wallet", async (Guid userId, ClaimsPrincipal user, WalletService service, CancellationToken ct) =>
                user.CanSee(userId) ? (await service.GetBalanceAsync(userId, ct)).ToHttp() : Error.Forbidden().ToProblem())
            .WithSummary("A wallet's balance: the owner, support or admin only (US-1.03).")
            .RequireAuthorization();

        accounts.MapGet(
                "/{userId:guid}/wallet/entries",
                async (Guid userId, int? skip, int? take, ClaimsPrincipal user, WalletService service, CancellationToken ct) =>
                    user.CanSee(userId)
                        ? (await service.GetEntriesAsync(userId, skip ?? 0, take ?? 50, ct)).ToHttp()
                        : Error.Forbidden().ToProblem())
            .WithSummary("A wallet's ledger entries, newest first (FR-5).")
            .RequireAuthorization();

        accounts.MapPost(
                "/me/wallet/top-ups",
                async (CardTopUpRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, ClaimsPrincipal user,
                    WalletService service, CancellationToken ct) =>
                    (await service.CardTopUpAsync(user.GetUserId(), key, request, ct)).ToHttp())
            .WithSummary("Top up your wallet by (simulated) card, no fee (US-1.05). Needs an Idempotency-Key.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Customer, Roles.Agent));

        // --- Agents -------------------------------------------------------------
        accounts.MapPost(
                "/agent/top-ups",
                async (AgentTopUpRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, ClaimsPrincipal user,
                    WalletService service, CancellationToken ct) =>
                    (await service.AgentCashTopUpAsync(user.GetUserId(), key, request, ct)).ToHttp())
            .WithSummary("Agent takes cash and tops up a registered customer (US-1.06). Needs an Idempotency-Key.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Agent));

        // --- Support and admin ----------------------------------------------------
        accounts.MapGet("/", async (string? phone, AccountService service, CancellationToken ct) =>
                (await service.FindByPhoneAsync(phone, ct)).ToHttp())
            .WithSummary("Find a user by phone number (support).")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Staff));

        accounts.MapPost(
                "/{userId:guid}/block",
                async (Guid userId, ReasonRequest request, ClaimsPrincipal user, AccountService service, CancellationToken ct) =>
                    (await service.BlockAsync(user.GetUserId(), userId, request, ct)).ToHttp())
            .WithSummary("Block an account (FR-21): no new payments or top-ups. Audited.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Staff));

        accounts.MapPost(
                "/{userId:guid}/unblock",
                async (Guid userId, ReasonRequest request, ClaimsPrincipal user, AccountService service, CancellationToken ct) =>
                    (await service.UnblockAsync(user.GetUserId(), userId, request, ct)).ToHttp())
            .WithSummary("Lift a manual block (FR-21). Audited.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Staff));

        accounts.MapPost(
                "/{userId:guid}/wallet/adjustments",
                async (Guid userId, AdjustmentRequest request, [FromHeader(Name = IdempotencyHeader)] string? key,
                    ClaimsPrincipal user, WalletService service, CancellationToken ct) =>
                    (await service.AdjustAsync(user.GetUserId(), userId, key, request, ct)).ToHttp())
            .WithSummary("Correct a wallet with an ADJUSTMENT entry (US-1.07, D-13). Audited. Needs an Idempotency-Key.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Staff));

        accounts.MapGet("/audit", async (Guid? subjectId, int? take, AccountService service, CancellationToken ct) =>
                Results.Ok(await service.GetAuditAsync(subjectId, take ?? 50, ct)))
            .WithSummary("The audit trail, newest first (FR-25).")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Staff));

        // --- Admin only -----------------------------------------------------------
        accounts.MapPost(
                "/{userId:guid}/verify",
                async (Guid userId, ReasonRequest request, ClaimsPrincipal user, AccountService service, CancellationToken ct) =>
                    (await service.VerifyAsync(user.GetUserId(), userId, request, ct)).ToHttp())
            .WithSummary("Upgrade a customer to VERIFIED (FR-2, D-16). Audited.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));

        accounts.MapPost(
                "/agents",
                async (CreateAgentRequest request, ClaimsPrincipal user, AccountService service, CancellationToken ct) =>
                {
                    var result = await service.CreateAgentAsync(user.GetUserId(), request, ct);
                    return result.IsSuccess
                        ? Results.Created($"/api/accounts/{result.Value.Id}", result.Value)
                        : result.Error.ToProblem();
                })
            .WithSummary("Open an agent account (FR-17). Audited.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));

        return endpoints;
    }
}
