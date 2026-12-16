using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PayLink.Contracts.Billers;
using PayLink.Modules.BillerIntegration.Adapters;
using PayLink.SharedKernel.Http;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.BillerIntegration.Api;

/// <summary>Where billers deliver results on their own (TopUpNet callbacks, D-12), under /api/biller-integration.</summary>
internal static class CallbackEndpoints
{
    public static IEndpointRouteBuilder MapCallbackEndpoints(this IEndpointRouteBuilder endpoints, string tag)
    {
        var group = endpoints.MapGroup("/api/biller-integration").WithTags(tag);

        group.MapPost(
                "/callbacks/{billerCode}",
                async (string billerCode, HttpRequest request, IEnumerable<IBillerCallbackReader> readers,
                    IBillerResultSink payments, CancellationToken ct) =>
                {
                    var reader = readers.FirstOrDefault(r => string.Equals(r.BillerCode, billerCode, StringComparison.OrdinalIgnoreCase));
                    if (reader is null)
                    {
                        return Error.NotFound("UNKNOWN_BILLER", $"No biller '{billerCode}' sends callbacks.").ToProblem();
                    }

                    var callback = await reader.ReadAsync(request, ct);
                    if (callback.IsFailure)
                    {
                        return callback.Error.ToProblem();
                    }

                    var effect = await payments.ApplyAsync(callback.Value.Reference, callback.Value.Answer, BillerAnswerSource.Callback, ct);
                    return effect == BillerResultEffect.UnknownReference
                        ? Error.NotFound("UNKNOWN_REFERENCE", "No payment has this reference.").ToProblem()
                        : Results.Ok(new { result = effect.ToString().ToUpperInvariant() });
                })
            .WithSummary("A biller reports a payment's result (TopUpNet, D-12). Signed with a shared secret (D-23).")
            .AllowAnonymous();

        return endpoints;
    }
}
