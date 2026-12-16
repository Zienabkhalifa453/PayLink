using PayLink.Contracts.Billers;
using PayLink.Contracts.Payments;
using PayLink.Modules.Reconciliation.Domain;

namespace PayLink.Modules.Reconciliation.Tests;

/// <summary>
/// US-10.01, D-13, D-17: what the nightly reconciliation concludes from PayLink's payments of one day and
/// the biller's settlement file for that day. The matcher only decides; the service applies the decisions.
/// </summary>
public sealed class SettlementMatcherTests
{
    private static readonly DateOnly _day = new(2026, 12, 15);
    private static readonly DateTimeOffset _created = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _now = new(2026, 12, 16, 6, 30, 0, TimeSpan.Zero);
    private static readonly TimeSpan _escalation = TimeSpan.FromHours(48);

    private static PaymentRecord Payment(string reference, PaymentRecordStatus status, decimal amount = 350.00m, DateTimeOffset? created = null) =>
        new(Guid.NewGuid(), reference, "electroco", amount, status, created ?? _created);

    private static SettlementFile File(params SettlementLine[] lines) => new("electroco", _day, lines);

    private static SettlementLine Line(string reference, decimal amount = 350.00m) => new(reference, amount, $"EC-{reference}");

    private static SettlementMatch Match(SettlementFile? file, params PaymentRecord[] payments) =>
        SettlementMatcher.Match(payments, file, _now, _escalation);

    [Fact]
    public void An_unknown_payment_in_the_file_is_completed()
    {
        // D-13: "Unknown, and in the biller's file -> Completed".
        var unknown = Payment("PL-1", PaymentRecordStatus.Unknown);

        var finding = Assert.Single(Match(File(Line("PL-1")), unknown).Findings);

        Assert.Equal(FindingTypes.ResolvedCompleted, finding.Type);
        Assert.Equal(unknown.PaymentId, finding.PaymentId);
        Assert.Equal("EC-PL-1", finding.BillerReference);
    }

    [Fact]
    public void An_unknown_payment_missing_from_a_received_file_is_refunded()
    {
        // D-13: "Unknown, not in a received file -> Failed -> Refunded".
        var unknown = Payment("PL-1", PaymentRecordStatus.Unknown);

        var finding = Assert.Single(Match(File(), unknown).Findings);

        Assert.Equal(FindingTypes.ResolvedRefunded, finding.Type);
        Assert.Equal(unknown.PaymentId, finding.PaymentId);
    }

    [Fact]
    public void A_refunded_payment_the_biller_lists_as_paid_is_flagged_and_nothing_else()
    {
        // Hard case #7: the money was returned but the biller has it. Support decides; no automatic change.
        var refunded = Payment("PL-1", PaymentRecordStatus.Refunded);

        var finding = Assert.Single(Match(File(Line("PL-1")), refunded).Findings);

        Assert.Equal(FindingTypes.RefundedButPaid, finding.Type);
        Assert.False(FindingTypes.ChangesThePayment(finding.Type));
    }

    [Fact]
    public void A_completed_payment_missing_from_the_file_is_flagged()
    {
        var completed = Payment("PL-1", PaymentRecordStatus.Completed);

        var finding = Assert.Single(Match(File(), completed).Findings);

        Assert.Equal(FindingTypes.MissingInFile, finding.Type);
        Assert.False(FindingTypes.ChangesThePayment(finding.Type));
    }

    [Fact]
    public void A_different_amount_is_flagged_with_both_amounts()
    {
        var completed = Payment("PL-1", PaymentRecordStatus.Completed, 350.00m);

        var finding = Assert.Single(Match(File(Line("PL-1", 351.00m)), completed).Findings);

        Assert.Equal(FindingTypes.AmountMismatch, finding.Type);
        Assert.Equal(350.00m, finding.PayLinkAmount);
        Assert.Equal(351.00m, finding.BillerAmount);
    }

    [Fact]
    public void An_unknown_payment_in_the_file_with_a_different_amount_is_completed_and_flagged()
    {
        var unknown = Payment("PL-1", PaymentRecordStatus.Unknown, 350.00m);

        var findings = Match(File(Line("PL-1", 300.00m)), unknown).Findings;

        Assert.Equal([FindingTypes.ResolvedCompleted, FindingTypes.AmountMismatch], findings.Select(f => f.Type));
    }

    [Fact]
    public void A_line_no_payment_has_is_flagged()
    {
        var finding = Assert.Single(Match(File(Line("PL-STRANGER"))).Findings);

        Assert.Equal(FindingTypes.UnknownToPayLink, finding.Type);
        Assert.Equal("PL-STRANGER", finding.Reference);
        Assert.Null(finding.PaymentId);
    }

    [Fact]
    public void Payments_that_agree_with_the_file_are_counted_as_matched()
    {
        var match = Match(
            File(Line("PL-1"), Line("PL-2")),
            Payment("PL-1", PaymentRecordStatus.Completed),
            Payment("PL-2", PaymentRecordStatus.Completed),
            Payment("PL-3", PaymentRecordStatus.Refunded));

        Assert.Empty(match.Findings);
        Assert.Equal(3, match.Matched);
    }

    [Fact]
    public void A_payment_still_in_progress_is_left_alone()
    {
        // Its answer may still come; and its line is not "unknown to PayLink".
        var match = Match(File(Line("PL-1")), Payment("PL-1", PaymentRecordStatus.InProgress), Payment("PL-2", PaymentRecordStatus.InProgress));

        Assert.Empty(match.Findings);
        Assert.Equal(0, match.Matched);
    }

    [Fact]
    public void Without_a_file_nothing_is_resolved_and_the_missing_file_is_flagged()
    {
        // D-17: no file -> the payments stay Unknown, FILE_MISSING is raised.
        var finding = Assert.Single(Match(null, Payment("PL-1", PaymentRecordStatus.Unknown), Payment("PL-2", PaymentRecordStatus.Completed)).Findings);

        Assert.Equal(FindingTypes.FileMissing, finding.Type);
        Assert.Null(finding.PaymentId);
    }

    [Fact]
    public void Without_a_file_an_unknown_payment_older_than_the_escalation_time_is_flagged()
    {
        // unknown.escalation_hours (48): it needs a person now.
        var old = Payment("PL-OLD", PaymentRecordStatus.Unknown, created: _now - TimeSpan.FromHours(49));
        var recent = Payment("PL-NEW", PaymentRecordStatus.Unknown, created: _now - TimeSpan.FromHours(20));

        var findings = Match(null, old, recent).Findings;

        Assert.Equal([FindingTypes.FileMissing, FindingTypes.UnknownTooLong], findings.Select(f => f.Type));
        Assert.Equal(old.PaymentId, findings[1].PaymentId);
    }

    [Fact]
    public void Only_resolutions_change_a_payment()
    {
        Assert.True(FindingTypes.ChangesThePayment(FindingTypes.ResolvedCompleted));
        Assert.True(FindingTypes.ChangesThePayment(FindingTypes.ResolvedRefunded));
        Assert.All(
            new[] { FindingTypes.RefundedButPaid, FindingTypes.MissingInFile, FindingTypes.AmountMismatch, FindingTypes.UnknownToPayLink, FindingTypes.FileMissing, FindingTypes.UnknownTooLong },
            type => Assert.False(FindingTypes.ChangesThePayment(type)));
    }

    [Theory]
    [InlineData("2026-12-15", "06:00", "2026-12-16T06:00:00Z")]
    [InlineData("2026-12-31", "02:30", "2027-01-01T02:30:00Z")]
    public void The_file_is_due_the_morning_after_the_business_day(string day, string dueTime, string expected)
    {
        // reconciliation.file_due_time; the business day is the UTC day.
        Assert.Equal(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            ReconciliationSchedule.FileDueAt(DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), TimeOnly.Parse(dueTime, System.Globalization.CultureInfo.InvariantCulture)));
    }
}
