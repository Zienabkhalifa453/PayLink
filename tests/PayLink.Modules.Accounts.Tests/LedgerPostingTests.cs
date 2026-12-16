using PayLink.Modules.Accounts.Domain;

namespace PayLink.Modules.Accounts.Tests;

/// <summary>
/// FR-5, US-1.03, US-1.07: every movement is balanced ledger entries, and a balance is only ever
/// the sum of entries. The numbers are Sara's 350.00 + 2.50 electricity bill.
/// </summary>
public sealed class LedgerPostingTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid _sara = Guid.NewGuid();
    private static readonly Guid _agent = Guid.NewGuid();
    private static readonly Guid _payment = Guid.NewGuid();

    [Theory]
    [InlineData("card top-up")]
    [InlineData("agent cash")]
    [InlineData("hold")]
    [InlineData("release")]
    [InlineData("capture")]
    [InlineData("capture with commission")]
    [InlineData("adjustment")]
    public void Every_movement_sums_to_zero_in_one_transaction(string movement)
    {
        var entries = Movement(movement);

        Assert.NotEmpty(entries);
        Assert.Equal(0m, entries.Sum(e => e.Amount));
        Assert.Single(entries.Select(e => e.TransactionId).Distinct());
    }

    [Fact]
    public void Card_top_up_credits_the_wallet_and_charges_no_fee()
    {
        var entries = Postings.CardTopUp(_sara, 500m, "TU-1", _now);

        Assert.Equal(new Balance(500m, 0m), Balance.Of(entries.Where(e => e.WalletId == _sara)));
        Assert.All(entries, e => Assert.Equal(LedgerEntryType.TopUp, e.Type));
        Assert.Equal(2, entries.Count); // wallet + card clearing, nothing for fees
    }

    [Fact]
    public void Agent_cash_moves_money_from_the_agent_to_the_customer()
    {
        var entries = Postings.AgentCashTopUp(_agent, _sara, 500m, "TU-2", _now);

        Assert.Equal(-500m, Balance.Of(entries.Where(e => e.WalletId == _agent)).Available);
        Assert.Equal(500m, Balance.Of(entries.Where(e => e.WalletId == _sara)).Available);
    }

    [Fact]
    public void Hold_moves_amount_plus_fee_from_available_to_held()
    {
        // US-1.03 AC1: TOPUP 1,000.00 and HOLD 352.50 -> available 647.50, held 352.50.
        var ledger = Postings.CardTopUp(_sara, 1_000m, "TU-3", _now)
            .Concat(Postings.Hold(_sara, _payment, 352.50m, "PL-1", _now));

        Assert.Equal(new Balance(647.50m, 352.50m), Balance.Of(ledger.Where(e => e.WalletId == _sara)));
    }

    [Fact]
    public void Release_gives_the_held_money_back()
    {
        var ledger = Postings.CardTopUp(_sara, 1_000m, "TU-4", _now)
            .Concat(Postings.Hold(_sara, _payment, 352.50m, "PL-2", _now))
            .Concat(Postings.Release(_sara, _payment, 352.50m, "PL-2", _now));

        Assert.Equal(new Balance(1_000m, 0m), Balance.Of(ledger.Where(e => e.WalletId == _sara)));
    }

    [Fact]
    public void Capture_empties_the_hold_and_pays_biller_and_fee_income()
    {
        // US-1.07 AC1: TOPUP 1,000.00, HOLD 352.50, CHARGE 352.50 -> available 647.50, held 0.00.
        var ledger = Postings.CardTopUp(_sara, 1_000m, "TU-5", _now)
            .Concat(Postings.Hold(_sara, _payment, 352.50m, "PL-3", _now))
            .Concat(Postings.Capture(_sara, _payment, 350m, 2.50m, null, 0m, "PL-3", _now))
            .ToList();

        Assert.Equal(new Balance(647.50m, 0m), Balance.Of(ledger.Where(e => e.WalletId == _sara)));
        Assert.Equal(350m, Balance.Of(ledger.Where(e => e.WalletId == SystemWallets.BillerSettlement)).Available);
        Assert.Equal(2.50m, Balance.Of(ledger.Where(e => e.WalletId == SystemWallets.FeeIncome)).Available);
    }

    [Fact]
    public void Agent_commission_is_paid_out_of_the_fee_income()
    {
        // D-05: 40% of the 2.50 fee = 1.00 to the agent; PayLink keeps 1.50.
        var entries = Postings.Capture(_agent, _payment, 350m, 2.50m, _agent, 1.00m, "PL-4", _now);

        Assert.Equal(1.50m, Balance.Of(entries.Where(e => e.WalletId == SystemWallets.FeeIncome)).Available);
        Assert.Contains(entries, e => e.WalletId == _agent && e.Type == LedgerEntryType.Commission && e.Amount == 1.00m);
    }

    [Fact]
    public void A_zero_fee_writes_no_fee_entry()
    {
        // During a promotion the fee is 0 (D-04): no FEE_INCOME line of 0.00.
        var entries = Postings.Capture(_sara, _payment, 350m, 0m, null, 0m, "PL-5", _now);

        Assert.DoesNotContain(entries, e => e.Type == LedgerEntryType.FeeIncome);
        Assert.All(entries, e => Assert.NotEqual(0m, e.Amount));
    }

    [Fact]
    public void Payment_entries_carry_the_payment_and_its_reference()
    {
        var entries = Postings.Hold(_sara, _payment, 352.50m, "PL-20261214-ABCDEF0123", _now);

        Assert.All(entries, e =>
        {
            Assert.Equal(_payment, e.PaymentId);
            Assert.Equal("PL-20261214-ABCDEF0123", e.Reference);
        });
    }

    private static IReadOnlyList<LedgerEntry> Movement(string movement) => movement switch
    {
        "card top-up" => Postings.CardTopUp(_sara, 500m, "TU", _now),
        "agent cash" => Postings.AgentCashTopUp(_agent, _sara, 500m, "TU", _now),
        "hold" => Postings.Hold(_sara, _payment, 352.50m, "PL", _now),
        "release" => Postings.Release(_sara, _payment, 352.50m, "PL", _now),
        "capture" => Postings.Capture(_sara, _payment, 350m, 2.50m, null, 0m, "PL", _now),
        "capture with commission" => Postings.Capture(_agent, _payment, 350m, 2.50m, _agent, 1.00m, "PL", _now),
        "adjustment" => Postings.Adjustment(_sara, -20m, "ADJ", _now),
        _ => throw new ArgumentOutOfRangeException(nameof(movement), movement, null),
    };
}
