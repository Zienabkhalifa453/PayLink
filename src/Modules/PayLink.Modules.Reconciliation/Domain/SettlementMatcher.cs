using PayLink.Contracts.Billers;
using PayLink.Contracts.Payments;

namespace PayLink.Modules.Reconciliation.Domain;

/// <param name="PayLinkStatus">The payment's status before reconciliation; null for a line PayLink does not know.</param>
public sealed record SettlementFinding(
    string Type,
    string? Reference,
    Guid? PaymentId,
    PaymentRecordStatus? PayLinkStatus,
    decimal? PayLinkAmount,
    decimal? BillerAmount,
    string? BillerReference);

/// <param name="Matched">Payments whose status the file agrees with.</param>
public sealed record SettlementMatch(IReadOnlyList<SettlementFinding> Findings, int Matched);

/// <summary>
/// Compares PayLink's payments of one biller and day with that biller's settlement file (US-10.01, D-13).
/// It only decides; <see cref="Application.ReconciliationService"/> applies the two resolutions.
/// </summary>
public static class SettlementMatcher
{
    /// <param name="file">null when there is no file and it is already due (D-17).</param>
    public static SettlementMatch Match(
        IReadOnlyList<PaymentRecord> payments, SettlementFile? file, DateTimeOffset now, TimeSpan unknownEscalation)
    {
        ArgumentNullException.ThrowIfNull(payments);
        return file is null ? WithoutFile(payments, now, unknownEscalation) : WithFile(payments, file);
    }

    /// <summary>D-17: nothing is resolved without the file; Unknown payments waiting too long are raised to a person.</summary>
    private static SettlementMatch WithoutFile(IReadOnlyList<PaymentRecord> payments, DateTimeOffset now, TimeSpan unknownEscalation)
    {
        var findings = new List<SettlementFinding> { new(FindingTypes.FileMissing, null, null, null, null, null, null) };
        findings.AddRange(payments
            .Where(p => p.Status == PaymentRecordStatus.Unknown && now - p.CreatedAt >= unknownEscalation)
            .Select(p => Finding(FindingTypes.UnknownTooLong, p, line: null)));
        return new SettlementMatch(findings, 0);
    }

    private static SettlementMatch WithFile(IReadOnlyList<PaymentRecord> payments, SettlementFile file)
    {
        // A reference listed twice counts once: the biller has the payment either way.
        var lines = file.Lines
            .GroupBy(l => l.Reference, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var findings = new List<SettlementFinding>();
        var matched = 0;

        foreach (var payment in payments)
        {
            lines.TryGetValue(payment.Reference, out var line);
            var before = findings.Count;
            switch (payment.Status)
            {
                case PaymentRecordStatus.Unknown:
                    findings.Add(Finding(line is null ? FindingTypes.ResolvedRefunded : FindingTypes.ResolvedCompleted, payment, line));
                    AddAmountMismatch(findings, payment, line);
                    continue;
                case PaymentRecordStatus.Completed when line is null:
                    findings.Add(Finding(FindingTypes.MissingInFile, payment, line));
                    break;
                case PaymentRecordStatus.Completed:
                    AddAmountMismatch(findings, payment, line);
                    break;
                case PaymentRecordStatus.Refunded when line is not null:
                    // Hard case #7: flagged only; support decides with the biller.
                    findings.Add(Finding(FindingTypes.RefundedButPaid, payment, line));
                    break;
                case PaymentRecordStatus.Refunded:
                    break;
                default:
                    // In progress: its answer may still come.
                    continue;
            }

            if (findings.Count == before)
            {
                matched++;
            }
        }

        var known = payments.Select(p => p.Reference).ToHashSet(StringComparer.Ordinal);
        findings.AddRange(lines.Values
            .Where(l => !known.Contains(l.Reference))
            .Select(l => new SettlementFinding(FindingTypes.UnknownToPayLink, l.Reference, null, null, null, l.Amount, l.BillerReference)));

        return new SettlementMatch(findings, matched);
    }

    private static void AddAmountMismatch(List<SettlementFinding> findings, PaymentRecord payment, SettlementLine? line)
    {
        if (line is not null && line.Amount != payment.Amount)
        {
            findings.Add(Finding(FindingTypes.AmountMismatch, payment, line));
        }
    }

    private static SettlementFinding Finding(string type, PaymentRecord payment, SettlementLine? line) =>
        new(type, payment.Reference, payment.PaymentId, payment.Status, payment.Amount, line?.Amount, line?.BillerReference);
}

/// <summary>When a biller's file is due. The business day is the UTC day (documented decision).</summary>
public static class ReconciliationSchedule
{
    /// <summary>reconciliation.file_due_time on the morning after the business day.</summary>
    public static DateTimeOffset FileDueAt(DateOnly businessDate, TimeOnly fileDueTime) =>
        new(businessDate.AddDays(1).ToDateTime(fileDueTime), TimeSpan.Zero);

    public static (DateTimeOffset From, DateTimeOffset To) DayOf(DateOnly businessDate) =>
        (new DateTimeOffset(businessDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
         new DateTimeOffset(businessDate.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
}
