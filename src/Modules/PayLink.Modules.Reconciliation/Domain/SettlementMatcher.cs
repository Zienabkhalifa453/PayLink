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

/// <summary>RED STUB.</summary>
public static class SettlementMatcher
{
    public static SettlementMatch Match(
        IReadOnlyList<PaymentRecord> payments, SettlementFile? file, DateTimeOffset now, TimeSpan unknownEscalation) =>
        throw new NotImplementedException();
}

/// <summary>RED STUB.</summary>
public static class ReconciliationSchedule
{
    public static DateTimeOffset FileDueAt(DateOnly businessDate, TimeOnly fileDueTime) => throw new NotImplementedException();
}
