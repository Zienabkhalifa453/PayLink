using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Accounts;
using PayLink.Modules.Payments.Domain;
using PayLink.Modules.Payments.Infrastructure;
using PayLink.SharedKernel.Results;
using PayLink.SharedKernel.Time;

namespace PayLink.Modules.Payments.Application;

/// <summary>
/// US-10.02 (FR-28): the totals of one business day, the calendar day in Cairo (D-01), for the Admin.
/// A payment counts on the day it reached its final state: Completed counts as paid, Failed or Refunded
/// (the biller refused it) as a failure of its biller. Commissions, Reversals and clawbacks come from the
/// ledger and are shown as separate lines, gross and net (D-39).
/// </summary>
public sealed class DailyTotalsService(
    PaymentsDbContext db,
    ILedgerQueries ledger,
    IOptionsSnapshot<PaymentsOptions> options,
    TimeProvider clock)
{
    private static readonly PaymentStatus[] _failed = [PaymentStatus.Failed, PaymentStatus.Refunded];

    public async Task<Result<DailyTotals>> ForDayAsync(string? date, CancellationToken ct)
    {
        var zoneId = options.Value.BusinessTimeZone;
        var zone = TimeZones.Find(zoneId);
        DateOnly day;
        if (string.IsNullOrWhiteSpace(date))
        {
            day = TimeZones.DayOf(clock.GetUtcNow(), zone);
        }
        else if (!DateOnly.TryParseExact(date.Trim(), "yyyy-MM-dd", out day))
        {
            return Error.Validation("date must be a day written as yyyy-MM-dd, e.g. 2026-11-24.");
        }

        var from = TimeZones.StartOfDay(day, zone);
        var to = TimeZones.StartOfDay(day.AddDays(1), zone);

        var finished = await db.Payments.AsNoTracking()
            .Where(p => p.UpdatedAt >= from && p.UpdatedAt < to
                && (p.Status == PaymentStatus.Completed || _failed.Contains(p.Status)))
            .Select(p => new { p.BillerCode, p.Status, p.Total, p.Fee })
            .ToListAsync(ct);
        var money = await ledger.TotalsAsync(from, to, ct);

        var billers = finished
            .GroupBy(p => p.BillerCode)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var paid = g.Where(p => p.Status == PaymentStatus.Completed).ToList();
                return new BillerTotals(g.Key, paid.Count, paid.Sum(p => p.Total), paid.Sum(p => p.Fee), g.Count(p => p.Status != PaymentStatus.Completed));
            })
            .ToList();

        var value = billers.Sum(b => b.Value);
        var fees = billers.Sum(b => b.Fees);
        return new DailyTotals(
            day,
            zoneId,
            billers.Sum(b => b.Payments),
            value,
            fees,
            money.CommissionsPaid,
            money.Reversals,
            money.CommissionClawbacks,
            value - money.Reversals,
            fees - money.CommissionsPaid + money.CommissionClawbacks,
            billers.Sum(b => b.Failures),
            billers);
    }
}

/// <param name="Value">Gross: the totals (amount + fee) of the Completed payments.</param>
/// <param name="NetValue">Value less the Reversals credited back that day.</param>
/// <param name="NetFeeIncome">Fees earned less commissions paid, plus commissions clawed back.</param>
public sealed record DailyTotals(
    DateOnly Date,
    string TimeZone,
    int Payments,
    decimal Value,
    decimal FeesEarned,
    decimal CommissionsPaid,
    decimal Reversals,
    decimal CommissionClawbacks,
    decimal NetValue,
    decimal NetFeeIncome,
    int Failures,
    IReadOnlyList<BillerTotals> Billers);

/// <param name="Failures">Payments the biller refused or that failed at the biller (Failed or Refunded).</param>
public sealed record BillerTotals(string BillerCode, int Payments, decimal Value, decimal Fees, int Failures);
