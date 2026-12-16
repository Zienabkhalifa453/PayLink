using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Accounts;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Catalog;
using PayLink.Contracts.Fees;
using PayLink.Modules.Payments.Domain;
using PayLink.Modules.Payments.Infrastructure;
using PayLink.SharedKernel.Results;
using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Payments.Application;

/// <summary>
/// US-3.01: the customer sees amount, fee and total before paying. No answer from the biller, no Quote (D-35).
/// An agent asks for a Quote on behalf of a registered customer, named by phone (US-7.01, D-06).
/// </summary>
public sealed class QuoteService(
    PaymentsDbContext db,
    IBillerCatalog catalog,
    IBillerGateway billers,
    IFeeCalculator fees,
    IAccountDirectory accounts,
    IOptionsSnapshot<PaymentsOptions> options,
    TimeProvider clock)
{
    private static readonly TimeSpan _patternTimeout = TimeSpan.FromMilliseconds(100);

    public async Task<Result<QuoteView>> CreateAsync(Guid callerId, bool callerIsAgent, QuoteRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (customerId, agentId) = (callerId, (Guid?)null);
        if (callerIsAgent)
        {
            if (string.IsNullOrWhiteSpace(request.CustomerPhone))
            {
                return Error.Validation("customerPhone is required: the registered customer whose bill you pay.");
            }

            var customer = await accounts.FindByPhoneAsync(request.CustomerPhone, ct);
            if (customer is null || customer.Role != Roles.Customer)
            {
                return PaymentErrors.CustomerNotFound;
            }

            (customerId, agentId) = (customer.UserId, callerId);
        }
        else if (request.CustomerPhone is not null)
        {
            return Error.Validation("customerPhone is only for agents paying for a customer.");
        }

        if (request.ServiceId is not { } serviceId)
        {
            return Error.Validation("serviceId is required.");
        }

        var service = await catalog.FindServiceAsync(serviceId, ct);
        if (service is null)
        {
            return PaymentErrors.ServiceNotFound;
        }

        if (!service.IsAvailable)
        {
            return PaymentErrors.BillerDisabled; // US-2.02 AC1.
        }

        var values = new List<string>();
        foreach (var field in service.Fields)
        {
            var value = ValueOf(request.Fields, field.Key);
            if (value is null || !Matches(value, field.Pattern))
            {
                return PaymentErrors.InvalidInput($"{field.Label} is missing or not in the right format.");
            }

            values.Add(value);
        }

        var accountNumber = values.FirstOrDefault() ?? string.Empty;
        decimal amount;
        if (service.AmountEntry == AmountEntry.BillerSetsAmount)
        {
            // FR-8: the biller says what is owed.
            var bill = await billers.InquireAsync(service.BillerCode, accountNumber, ct);
            if (bill.IsFailure)
            {
                return bill.Error;
            }

            amount = bill.Value;
        }
        else if (request.Amount is { } entered && entered > 0m && decimal.Round(entered, 2) == entered)
        {
            amount = entered; // D-03: e.g. a mobile top-up.
        }
        else
        {
            return PaymentErrors.InvalidInput("amount must be a positive amount with at most 2 decimals.");
        }

        var fee = fees.CalculateFee(service.BillerCode, service.Category, amount);
        var quote = Quote.Create(
            customerId, service, accountNumber, fee.Amount, fee.Fee, clock.GetUtcNow(), TimeSpan.FromMinutes(options.Value.QuoteTtlMinutes),
            agentId);
        db.Quotes.Add(quote);
        await db.SaveChangesAsync(ct);

        return new QuoteView(
            quote.Id, quote.ServiceId, quote.BillerCode, quote.BillerName, quote.ServiceName, quote.Category,
            quote.AccountNumber, quote.Amount, quote.Fee, quote.Total, "EGP", quote.ExpiresAt);
    }

    /// <summary>Field keys are matched without regard to case: meterNumber, MeterNumber...</summary>
    private static string? ValueOf(IReadOnlyDictionary<string, string?>? fields, string key) =>
        fields?.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase)).Value?.Trim();

    private static bool Matches(string value, string pattern)
    {
        try
        {
            return Regex.IsMatch(value, pattern, RegexOptions.None, _patternTimeout);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}
