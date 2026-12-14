using PayLink.Modules.Payments.Domain;

namespace PayLink.Modules.Payments.Tests;

/// <summary>
/// FR-11: a payment follows the life cycle of §2.5 and no other transitions.
/// The two matrix tests try every step from every state against the brief's table.
/// </summary>
public sealed class PaymentLifecycleTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 14, 10, 0, 0, TimeSpan.FromHours(2));

    private static readonly NewPayment _saraPaysElectroCo = new(
        CustomerId: Guid.NewGuid(),
        AgentId: null,
        BillerServiceId: Guid.NewGuid(),
        BillerCode: "electroco",
        AccountNumber: "METER-1001",
        Amount: 350.00m,
        Fee: 2.50m);

    /// <summary>Steps PayLink itself takes. A step §2.5 does not allow is a bug, so it throws.</summary>
    public enum Step
    {
        HoldFunds,
        Reject,
        SendToBiller,
        TimeOut,
        Refund,
    }

    /// <summary>§2.5 rows for PayLink's own steps: (from, step) → to. Anything else must throw.</summary>
    private static readonly Dictionary<(PaymentStatus From, Step Step), PaymentStatus> _allowedSteps = new()
    {
        [(PaymentStatus.Initiated, Step.HoldFunds)] = PaymentStatus.FundsHeld,
        [(PaymentStatus.Initiated, Step.Reject)] = PaymentStatus.Rejected,
        [(PaymentStatus.FundsHeld, Step.SendToBiller)] = PaymentStatus.SentToBiller,
        [(PaymentStatus.SentToBiller, Step.TimeOut)] = PaymentStatus.Unknown,
        [(PaymentStatus.Failed, Step.Refund)] = PaymentStatus.Refunded,
    };

    public static TheoryData<PaymentStatus, Step> EveryStateAndStep()
    {
        var data = new TheoryData<PaymentStatus, Step>();
        foreach (var status in Enum.GetValues<PaymentStatus>())
        {
            foreach (var step in Enum.GetValues<Step>())
            {
                data.Add(status, step);
            }
        }

        return data;
    }

    public static TheoryData<PaymentStatus, TransitionResult, PaymentStatus> ConfirmationOutcomes => new()
    {
        { PaymentStatus.SentToBiller, TransitionResult.Applied, PaymentStatus.Completed },
        { PaymentStatus.Unknown, TransitionResult.Applied, PaymentStatus.Completed },
        { PaymentStatus.Completed, TransitionResult.IgnoredDuplicate, PaymentStatus.Completed },
        { PaymentStatus.Failed, TransitionResult.Conflict, PaymentStatus.Failed },
        { PaymentStatus.Refunded, TransitionResult.Conflict, PaymentStatus.Refunded },
        { PaymentStatus.Initiated, TransitionResult.Conflict, PaymentStatus.Initiated },
        { PaymentStatus.FundsHeld, TransitionResult.Conflict, PaymentStatus.FundsHeld },
        { PaymentStatus.Rejected, TransitionResult.Conflict, PaymentStatus.Rejected },
    };

    public static TheoryData<PaymentStatus, TransitionResult, PaymentStatus> RefusalOutcomes => new()
    {
        { PaymentStatus.SentToBiller, TransitionResult.Applied, PaymentStatus.Failed },
        { PaymentStatus.Unknown, TransitionResult.Applied, PaymentStatus.Failed },
        { PaymentStatus.Failed, TransitionResult.IgnoredDuplicate, PaymentStatus.Failed },
        { PaymentStatus.Refunded, TransitionResult.IgnoredDuplicate, PaymentStatus.Refunded },
        { PaymentStatus.Completed, TransitionResult.Conflict, PaymentStatus.Completed },
        { PaymentStatus.Initiated, TransitionResult.Conflict, PaymentStatus.Initiated },
        { PaymentStatus.FundsHeld, TransitionResult.Conflict, PaymentStatus.FundsHeld },
        { PaymentStatus.Rejected, TransitionResult.Conflict, PaymentStatus.Rejected },
    };

    [Fact]
    public void New_payment_is_Initiated_with_a_unique_reference_and_the_total()
    {
        var payment = Payment.Initiate(_saraPaysElectroCo, _now);

        Assert.Equal(PaymentStatus.Initiated, payment.Status);
        Assert.Equal(352.50m, payment.Total);
        Assert.Matches("^PL-20261214-[0-9A-F]{10}$", payment.Reference);
        Assert.NotEqual(Guid.Empty, payment.Id);
        Assert.Equal(_now, payment.CreatedAt);
        var first = Assert.Single(payment.History);
        Assert.Null(first.From);
        Assert.Equal(PaymentStatus.Initiated, first.To);
    }

    [Fact]
    public void Two_payments_never_share_a_reference()
    {
        var references = Enumerable.Range(0, 1000)
            .Select(_ => Payment.Initiate(_saraPaysElectroCo, _now).Reference)
            .ToHashSet();

        Assert.Equal(1000, references.Count);
    }

    [Fact]
    public void Happy_path_ends_Completed_with_the_biller_reference_and_full_history()
    {
        var payment = Payment.Initiate(_saraPaysElectroCo, _now);

        payment.MarkFundsHeld(_now);
        payment.MarkSentToBiller(_now);
        var result = payment.Complete("ELC-778899", _now.AddSeconds(1));

        Assert.Equal(TransitionResult.Applied, result);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Equal("ELC-778899", payment.BillerReference);
        Assert.True(payment.IsFinal);
        Assert.Equal(_now.AddSeconds(1), payment.UpdatedAt);
        Assert.Equal(
            new[] { PaymentStatus.Initiated, PaymentStatus.FundsHeld, PaymentStatus.SentToBiller, PaymentStatus.Completed },
            payment.History.Select(h => h.To));
    }

    [Fact]
    public void Rejected_payment_keeps_the_reason_and_is_final()
    {
        var payment = Payment.Initiate(_saraPaysElectroCo, _now);

        payment.Reject("DAILY_LIMIT_EXCEEDED", "Daily limit of 5,000 EGP reached.", _now);

        Assert.Equal(PaymentStatus.Rejected, payment.Status);
        Assert.Equal("DAILY_LIMIT_EXCEEDED", payment.FailureCode);
        Assert.Equal("Daily limit of 5,000 EGP reached.", payment.FailureReason);
        Assert.Equal("Daily limit of 5,000 EGP reached.", payment.History[^1].Reason);
        Assert.True(payment.IsFinal);
    }

    [Fact]
    public void Biller_refusal_fails_the_payment_and_the_refund_finishes_it()
    {
        var payment = PaymentIn(PaymentStatus.SentToBiller);

        var result = payment.Fail("AQ-102", "Amount is above the bill amount.", _now);

        Assert.Equal(TransitionResult.Applied, result);
        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.False(payment.IsFinal); // the hold still has to be released
        Assert.Equal("AQ-102", payment.FailureCode);

        payment.MarkRefunded(_now);

        Assert.Equal(PaymentStatus.Refunded, payment.Status);
        Assert.True(payment.IsFinal);
    }

    [Fact]
    public void Timeout_makes_the_payment_Unknown_which_is_not_final()
    {
        var payment = PaymentIn(PaymentStatus.SentToBiller);

        payment.MarkUnknown(_now);

        Assert.Equal(PaymentStatus.Unknown, payment.Status);
        Assert.False(payment.IsFinal);
    }

    [Fact]
    public void Unknown_payment_is_never_refunded_directly()
    {
        var payment = PaymentIn(PaymentStatus.Unknown);

        var error = Assert.Throws<InvalidPaymentTransitionException>(() => payment.MarkRefunded(_now));

        Assert.Equal(PaymentStatus.Unknown, error.From);
        Assert.Equal(PaymentStatus.Unknown, payment.Status);
    }

    [Fact]
    public void Second_success_callback_is_ignored_and_history_is_unchanged()
    {
        var payment = PaymentIn(PaymentStatus.Completed);
        var historyBefore = payment.History.Count;

        var result = payment.Complete("TOP-1", _now.AddMinutes(3));

        Assert.Equal(TransitionResult.IgnoredDuplicate, result);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Equal(historyBefore, payment.History.Count);
    }

    [Theory]
    [MemberData(nameof(EveryStateAndStep))]
    public void Only_the_steps_in_the_brief_change_the_state(PaymentStatus from, Step step)
    {
        var payment = PaymentIn(from);

        if (_allowedSteps.TryGetValue((from, step), out var expected))
        {
            Take(step, payment);
            Assert.Equal(expected, payment.Status);
        }
        else
        {
            Assert.Throws<InvalidPaymentTransitionException>(() => Take(step, payment));
            Assert.Equal(from, payment.Status);
        }
    }

    [Theory]
    [MemberData(nameof(ConfirmationOutcomes))]
    public void Biller_confirmation_outcome_depends_on_the_state(
        PaymentStatus from, TransitionResult expectedResult, PaymentStatus expectedStatus)
    {
        var payment = PaymentIn(from);

        var result = payment.Complete("BILLER-REF", _now);

        Assert.Equal(expectedResult, result);
        Assert.Equal(expectedStatus, payment.Status);
    }

    [Theory]
    [MemberData(nameof(RefusalOutcomes))]
    public void Biller_refusal_outcome_depends_on_the_state(
        PaymentStatus from, TransitionResult expectedResult, PaymentStatus expectedStatus)
    {
        var payment = PaymentIn(from);

        var result = payment.Fail("REFUSED", "Biller refused the payment.", _now);

        Assert.Equal(expectedResult, result);
        Assert.Equal(expectedStatus, payment.Status);
    }

    private static void Take(Step step, Payment payment)
    {
        switch (step)
        {
            case Step.HoldFunds:
                payment.MarkFundsHeld(_now);
                break;
            case Step.Reject:
                payment.Reject("INSUFFICIENT_FUNDS", "Balance too low.", _now);
                break;
            case Step.SendToBiller:
                payment.MarkSentToBiller(_now);
                break;
            case Step.TimeOut:
                payment.MarkUnknown(_now);
                break;
            case Step.Refund:
                payment.MarkRefunded(_now);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step, null);
        }
    }

    /// <summary>Drives a new payment to <paramref name="status"/> through allowed transitions only.</summary>
    private static Payment PaymentIn(PaymentStatus status)
    {
        var payment = Payment.Initiate(_saraPaysElectroCo, _now);
        switch (status)
        {
            case PaymentStatus.Initiated:
                break;
            case PaymentStatus.Rejected:
                payment.Reject("INSUFFICIENT_FUNDS", "Balance too low.", _now);
                break;
            case PaymentStatus.FundsHeld:
                payment.MarkFundsHeld(_now);
                break;
            default:
                payment.MarkFundsHeld(_now);
                payment.MarkSentToBiller(_now);
                ContinueFromSentToBiller(payment, status);
                break;
        }

        Assert.Equal(status, payment.Status);
        return payment;
    }

    private static void ContinueFromSentToBiller(Payment payment, PaymentStatus status)
    {
        switch (status)
        {
            case PaymentStatus.Completed:
                payment.Complete("BILLER-REF", _now);
                break;
            case PaymentStatus.Unknown:
                payment.MarkUnknown(_now);
                break;
            case PaymentStatus.Failed:
                payment.Fail("REFUSED", "Biller refused.", _now);
                break;
            case PaymentStatus.Refunded:
                payment.Fail("REFUSED", "Biller refused.", _now);
                payment.MarkRefunded(_now);
                break;
        }
    }
}
