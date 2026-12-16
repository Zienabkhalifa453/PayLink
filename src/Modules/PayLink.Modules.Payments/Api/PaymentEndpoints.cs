using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using PayLink.Modules.Payments.Application;
using PayLink.SharedKernel.Http;
using PayLink.SharedKernel.Results;
using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Payments.Api;

/// <summary>REST endpoints of Payment Processing, under /api/payments.</summary>
internal static class PaymentEndpoints
{
    public const string IdempotencyHeader = "Idempotency-Key";

    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder endpoints, string tag)
    {
        var payments = endpoints.MapGroup("/api/payments").WithTags(tag);

        payments.MapPost("/quotes", async (QuoteRequest request, ClaimsPrincipal user, QuoteService quotes, CancellationToken ct) =>
                {
                    var result = await quotes.CreateAsync(user.GetUserId(), user.IsInRole(Roles.Agent), request, ct);
                    return result.IsSuccess
                        ? Results.Created($"/api/payments/quotes/{result.Value.QuoteId}", result.Value)
                        : result.Error.ToProblem();
                })
            .WithSummary("See amount, fee and total before paying (US-3.01). The Quote is valid for quote.ttl_minutes. "
                + "An agent adds customerPhone: the registered customer whose bill the agent pays (US-7.01).")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Customer, Roles.Agent));

        payments.MapPost(
                "/",
                async (PayRequest request, [FromHeader(Name = IdempotencyHeader)] string? key, ClaimsPrincipal user,
                    PaymentService service, CancellationToken ct) =>
                    ToResponse(await service.PayAsync(user.GetUserId(), key, request, ct)))
            .WithSummary("Pay a Quote from your wallet (US-4.01); an agent pays from the agent's wallet (US-7.01). "
                + "Needs an Idempotency-Key. 200 Completed; 202 being processed (do not pay again); 422 not paid, with the reason.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Customer, Roles.Agent));

        payments.MapGet("/search", async (string? reference, PaymentSearchService search, CancellationToken ct) =>
                (await search.FindAsync(reference, ct)).ToHttp())
            .WithSummary("Support: find a payment by its PayLink or biller reference, with its full history, "
                + "ledger entries, messages and biller answers (US-9.01).")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Staff));

        payments.MapGet("/{paymentId:guid}", async (Guid paymentId, ClaimsPrincipal user, PaymentService service, CancellationToken ct) =>
                {
                    var result = await service.GetAsync(paymentId, ct);
                    if (result.IsSuccess && !user.CanSee(result.Value.CustomerId) && result.Value.AgentId != user.GetUserId())
                    {
                        return Error.Forbidden().ToProblem();
                    }

                    return result.ToHttp();
                })
            .WithSummary("A payment with its status history (FR-20): its customer, the agent who paid it, support or admin only.")
            .RequireAuthorization();

        payments.MapPost(
                "/{paymentId:guid}/reversal",
                async (Guid paymentId, ReversalRequest request, ClaimsPrincipal user, ReversalService reversals, CancellationToken ct) =>
                    (await reversals.RequestAsync(user.GetUserId(), paymentId, request, ct)).ToHttp())
            .WithSummary("Customer: ask for a Reversal of a Completed payment, with a reason; support decides (US-9.03).")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Customer));

        var reversalsGroup = endpoints.MapGroup("/api/reversals").WithTags(tag)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Staff));

        reversalsGroup.MapGet("/", async (string? status, ReversalService reversals, CancellationToken ct) =>
                (await reversals.ListAsync(status, ct)).ToHttp())
            .WithSummary("Support: Reversals in one status, REQUESTED by default, oldest first (US-9.03).");

        reversalsGroup.MapPost("/{reversalId:guid}/approve", async (Guid reversalId, ClaimsPrincipal user, ReversalService reversals, CancellationToken ct) =>
                (await reversals.ApproveAsync(user.GetUserId(), reversalId, ct)).ToHttp())
            .WithSummary("Support: approve a Reversal. The customer gets amount + fee back from PayLink; an agent's commission is clawed back.");

        reversalsGroup.MapPost(
                "/{reversalId:guid}/reject",
                async (Guid reversalId, ReversalRequest request, ClaimsPrincipal user, ReversalService reversals, CancellationToken ct) =>
                    (await reversals.RejectAsync(user.GetUserId(), reversalId, request, ct)).ToHttp())
            .WithSummary("Support: reject a Reversal, with a reason. No money moves.");

        endpoints.MapGet("/api/reports/daily-totals", async (string? date, DailyTotalsService totals, CancellationToken ct) =>
                (await totals.ForDayAsync(date, ct)).ToHttp())
            .WithTags(tag)
            .WithSummary("Admin: payments, value, fees, commissions, Reversals and failures per biller for one Cairo business day "
                + "(US-10.02). date is yyyy-MM-dd; without it, today.")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin));

        return endpoints;
    }

    /// <summary>
    /// The same answer for the first request and every repeat (D-08): 200 when it went through, 202 while
    /// the result is not known (hard case #2: "being processed"), 422 when it did not go through.
    /// </summary>
    private static IResult ToResponse(Result<PaymentView> result)
    {
        if (result.IsFailure)
        {
            return result.Error.ToProblem();
        }

        var payment = result.Value;
        if (payment.Failed)
        {
            var code = payment.FailureCode ?? "PAYMENT_FAILED";
            return Results.Problem(
                title: code,
                detail: payment.Message,
                statusCode: StatusCodes.Status422UnprocessableEntity,
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = code,
                    ["paymentId"] = payment.PaymentId,
                    ["reference"] = payment.Reference,
                    ["paymentStatus"] = payment.Status.ToString(),
                });
        }

        return payment.Status == Domain.PaymentStatus.Completed
            ? Results.Ok(payment)
            : Results.Accepted($"/api/payments/{payment.PaymentId}", payment);
    }
}
