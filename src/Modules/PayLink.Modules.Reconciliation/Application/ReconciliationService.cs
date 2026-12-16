using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Payments;
using PayLink.Modules.Reconciliation.Domain;
using PayLink.Modules.Reconciliation.Infrastructure;

namespace PayLink.Modules.Reconciliation.Application;

/// <summary>
/// The nightly reconciliation (US-10.01, D-13, D-17): fetches a biller's settlement file for a day, lets
/// <see cref="SettlementMatcher"/> compare it with PayLink's payments, applies the two resolutions as
/// biller answers (through IBillerResultSink, like any other answer) and stores what it found.
/// </summary>
public sealed class ReconciliationService
{
    /// <summary>The reason a customer reads when reconciliation fails an Unknown payment.</summary>
    public const string NotInSettlementReason = "The biller's settlement file does not list this payment.";

    private readonly ReconciliationDbContext _db;
    private readonly IBillerGateway _gateway;
    private readonly IPaymentRecords _payments;
    private readonly IBillerResultSink _results;
    private readonly ReconciliationOptions _options;

    internal ReconciliationService(
        ReconciliationDbContext db,
        IBillerGateway gateway,
        IPaymentRecords payments,
        IBillerResultSink results,
        IOptionsSnapshot<ReconciliationOptions> options)
    {
        _db = db;
        _gateway = gateway;
        _payments = payments;
        _results = results;
        _options = options.Value;
    }

    public async Task<ReconciliationRunView> RunAsync(string billerCode, DateOnly businessDate, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var (from, to) = ReconciliationSchedule.DayOf(businessDate);
        var payments = await _payments.ForBillerAsync(billerCode, from, to, cancellationToken);
        var file = await _gateway.GetSettlementAsync(billerCode, businessDate, cancellationToken);

        // A run still waiting for this day's file carries on; a finished one is kept and a new run starts.
        var run = await _db.Runs
            .Where(r => r.BillerCode == billerCode && r.BusinessDate == businessDate && r.Status == RunStatus.Waiting)
            .OrderByDescending(r => r.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (run is null)
        {
            run = ReconciliationRun.Start(billerCode, businessDate, now);
            _db.Runs.Add(run);
        }

        if (file.IsFailure && now < ReconciliationSchedule.FileDueAt(businessDate, _options.FileDueTime))
        {
            run.KeepWaiting(now);
            await _db.SaveChangesAsync(cancellationToken);
            return ReconciliationRunView.From(run);
        }

        var received = file.IsSuccess ? file.Value : null;
        var match = SettlementMatcher.Match(payments, received, now, TimeSpan.FromHours(_options.UnknownEscalationHours));
        var findings = new List<ReconciliationFinding>();
        foreach (var finding in match.Findings)
        {
            var outcome = await ResolveAsync(finding, cancellationToken);
            findings.Add(ReconciliationFinding.From(run.Id, finding, outcome?.ToString()));
        }

        run.Finish(received is not null, received?.Lines.Count ?? 0, match.Matched, findings, now);
        await _db.SaveChangesAsync(cancellationToken);
        return ReconciliationRunView.From(run);
    }

    /// <summary>
    /// One round of the nightly worker: every biller that had payments yesterday (UTC) and has no finished
    /// run for that day yet. A file that is late keeps the run Waiting until reconciliation.file_due_time.
    /// </summary>
    public async Task<int> RunNightlyAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var yesterday = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-1);
        var (from, to) = ReconciliationSchedule.DayOf(yesterday);
        var runs = 0;
        foreach (var billerCode in await _payments.BillersWithPaymentsAsync(from, to, cancellationToken))
        {
            var finished = await _db.Runs.AnyAsync(
                r => r.BillerCode == billerCode && r.BusinessDate == yesterday && r.Status != RunStatus.Waiting, cancellationToken);
            if (!finished && _gateway.HasIntegration(billerCode))
            {
                await RunAsync(billerCode, yesterday, now, cancellationToken);
                runs++;
            }
        }

        return runs;
    }

    private async Task<BillerResultEffect?> ResolveAsync(SettlementFinding finding, CancellationToken cancellationToken) => finding.Type switch
    {
        FindingTypes.ResolvedCompleted => await _results.ApplyAsync(
            finding.Reference!, BillerAnswer.Confirmed(finding.BillerReference), BillerAnswerSource.Reconciliation, cancellationToken),
        FindingTypes.ResolvedRefunded => await _results.ApplyAsync(
            finding.Reference!, BillerAnswer.Refused("NOT_IN_SETTLEMENT", NotInSettlementReason), BillerAnswerSource.Reconciliation, cancellationToken),
        _ => null,
    };
}
