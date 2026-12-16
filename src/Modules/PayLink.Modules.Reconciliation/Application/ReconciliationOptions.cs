namespace PayLink.Modules.Reconciliation.Application;

/// <summary>The "Reconciliation" section of appsettings.json (D-13, D-17, FR-24).</summary>
public sealed class ReconciliationOptions
{
    public const string SectionName = "Reconciliation";

    /// <summary>reconciliation.file_due_time: by this UTC time on the next morning the biller's file must be there.</summary>
    public TimeOnly FileDueTime { get; set; } = new(6, 0);

    /// <summary>unknown.escalation_hours: an Unknown payment this old is raised to support.</summary>
    public int UnknownEscalationHours { get; set; } = 48;

    /// <summary>How often the nightly worker checks for days to reconcile; 0 turns it off (the tests run it themselves).</summary>
    public int PollMinutes { get; set; } = 15;
}
