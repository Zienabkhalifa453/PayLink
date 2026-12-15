using PayLink.Modules.Reconciliation.Domain;

namespace PayLink.Modules.Reconciliation.Application;

public sealed record ReconciliationRunView(
    Guid Id,
    string BillerCode,
    DateOnly BusinessDate,
    RunStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset CheckedAt,
    DateTimeOffset? FinishedAt,
    int FileLines,
    int Matched,
    IReadOnlyList<ReconciliationFindingView> Findings)
{
    internal static ReconciliationRunView From(ReconciliationRun run) => new(
        run.Id, run.BillerCode, run.BusinessDate, run.Status, run.StartedAt, run.CheckedAt, run.FinishedAt, run.FileLines, run.Matched,
        run.Findings.Select(ReconciliationFindingView.From).ToList());
}

/// <param name="Outcome">For a resolution: what it did to the payment (Applied, Duplicate, Conflict...). Null for a flag.</param>
public sealed record ReconciliationFindingView(
    string Type,
    string? Reference,
    Guid? PaymentId,
    string? PayLinkStatus,
    decimal? PayLinkAmount,
    decimal? BillerAmount,
    string? BillerReference,
    string? Outcome)
{
    internal static ReconciliationFindingView From(ReconciliationFinding f) =>
        new(f.Type, f.Reference, f.PaymentId, f.PayLinkStatus, f.PayLinkAmount, f.BillerAmount, f.BillerReference, f.Outcome);
}

/// <summary>A run in a list: the counts, without the findings.</summary>
public sealed record ReconciliationRunSummary(
    Guid Id, string BillerCode, DateOnly BusinessDate, RunStatus Status, DateTimeOffset StartedAt, int FileLines, int Matched, int FindingCount);
