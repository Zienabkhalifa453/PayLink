namespace PayLink.Modules.Reconciliation.Domain;

/// <summary>Waiting: no file yet and it is not due; FileMissing: no file by the due time (D-17); Completed: the file was compared.</summary>
public enum RunStatus
{
    Waiting,
    Completed,
    FileMissing,
}

/// <summary>One reconciliation of one biller's business day (US-10.01).</summary>
public sealed class ReconciliationRun
{
    private readonly List<ReconciliationFinding> _findings = [];

    private ReconciliationRun()
    {
    }

    public Guid Id { get; private set; }

    public string BillerCode { get; private set; } = "";

    /// <summary>The UTC day whose payments are compared.</summary>
    public DateOnly BusinessDate { get; private set; }

    public RunStatus Status { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    /// <summary>The last time this run looked for the file (a Waiting run is looked at again).</summary>
    public DateTimeOffset CheckedAt { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>Lines in the biller's file.</summary>
    public int FileLines { get; private set; }

    /// <summary>Payments the file agrees with.</summary>
    public int Matched { get; private set; }

    public IReadOnlyList<ReconciliationFinding> Findings => _findings;

    public static ReconciliationRun Start(string billerCode, DateOnly businessDate, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        BillerCode = billerCode,
        BusinessDate = businessDate,
        Status = RunStatus.Waiting,
        StartedAt = now,
        CheckedAt = now,
    };

    /// <summary>No file yet, and it is not due: nothing changes, look again later.</summary>
    public void KeepWaiting(DateTimeOffset now) => CheckedAt = now;

    public void Finish(bool fileReceived, int fileLines, int matched, IEnumerable<ReconciliationFinding> findings, DateTimeOffset now)
    {
        Status = fileReceived ? RunStatus.Completed : RunStatus.FileMissing;
        FileLines = fileLines;
        Matched = matched;
        _findings.AddRange(findings);
        CheckedAt = now;
        FinishedAt = now;
    }
}

/// <summary>One thing the run found, as stored; see <see cref="FindingTypes"/>.</summary>
public sealed class ReconciliationFinding
{
    private ReconciliationFinding()
    {
    }

    public Guid Id { get; private set; }

    public Guid RunId { get; private set; }

    public string Type { get; private set; } = "";

    public string? Reference { get; private set; }

    public Guid? PaymentId { get; private set; }

    /// <summary>The payment's status before the run (Unknown, Completed, Refunded...).</summary>
    public string? PayLinkStatus { get; private set; }

    public decimal? PayLinkAmount { get; private set; }

    public decimal? BillerAmount { get; private set; }

    public string? BillerReference { get; private set; }

    /// <summary>For a resolution: what it did to the payment (Applied, Duplicate, Conflict...). Null for a flag.</summary>
    public string? Outcome { get; private set; }

    public static ReconciliationFinding From(Guid runId, SettlementFinding finding, string? outcome)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return new ReconciliationFinding
        {
            Id = Guid.NewGuid(),
            RunId = runId,
            Type = finding.Type,
            Reference = finding.Reference,
            PaymentId = finding.PaymentId,
            PayLinkStatus = finding.PayLinkStatus?.ToString(),
            PayLinkAmount = finding.PayLinkAmount,
            BillerAmount = finding.BillerAmount,
            BillerReference = finding.BillerReference,
            Outcome = outcome,
        };
    }
}
