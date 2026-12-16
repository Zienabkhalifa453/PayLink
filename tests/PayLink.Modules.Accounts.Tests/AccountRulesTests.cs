using PayLink.Contracts.Accounts;
using PayLink.Modules.Accounts.Domain;
using PayLink.SharedKernel.Security;

namespace PayLink.Modules.Accounts.Tests;

/// <summary>FR-1, FR-2, D-16, D-36: who can register, and who can be verified.</summary>
public sealed class AccountRulesTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("01012345678", true)]
    [InlineData("01112345678", true)]
    [InlineData("01212345678", true)]
    [InlineData("01512345678", true)]
    [InlineData("01312345678", false)] // no 013 network
    [InlineData("0101234567", false)]  // 10 digits
    [InlineData("+201012345678", false)]
    [InlineData("0101234567a", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Phone_must_be_an_Egyptian_mobile_number(string? phone, bool valid)
    {
        Assert.Equal(valid, PhoneNumber.IsValid(phone));
    }

    [Fact]
    public void New_customer_is_basic_and_has_a_wallet()
    {
        var sara = User.Create("01012345678", "Sara", Roles.Customer, _now);

        Assert.Equal(VerificationLevel.Basic, sara.VerificationLevel);
        Assert.True(sara.HasWallet);
        Assert.Null(sara.ShopName);
    }

    [Fact]
    public void Agent_has_a_wallet_and_a_shop_but_no_verification_level()
    {
        var agent = User.Create("01112345678", "Ahmed", Roles.Agent, _now, "Ahmed Mobile Shop");

        Assert.True(agent.HasWallet);
        Assert.Equal("Ahmed Mobile Shop", agent.ShopName);
        Assert.Null(agent.VerificationLevel);
    }

    [Theory]
    [InlineData(Roles.Support)]
    [InlineData(Roles.Admin)]
    public void Staff_have_no_wallet(string role)
    {
        Assert.False(User.Create("01212345678", "Staff", role, _now).HasWallet);
    }

    [Fact]
    public void Admin_upgrades_a_basic_customer_to_verified_once()
    {
        var sara = User.Create("01012345678", "Sara", Roles.Customer, _now);

        Assert.True(sara.Verify().IsSuccess);
        Assert.Equal(VerificationLevel.Verified, sara.VerificationLevel);

        var again = sara.Verify();
        Assert.True(again.IsFailure);
        Assert.Equal("ALREADY_VERIFIED", again.Error.Code);
    }

    [Fact]
    public void Only_customers_can_be_verified()
    {
        var agent = User.Create("01112345678", "Ahmed", Roles.Agent, _now, "Shop");

        Assert.Equal("CUSTOMER_NOT_FOUND", agent.Verify().Error.Code);
    }

    [Fact]
    public void A_closed_hold_cannot_be_closed_again()
    {
        var hold = Hold.Place(Guid.NewGuid(), Guid.NewGuid(), 352.50m, "PL-1", _now);
        hold.Release(_now);

        Assert.Equal(HoldStatus.Released, hold.Status);
        Assert.Throws<InvalidOperationException>(() => hold.Capture(_now));
    }

    [Fact]
    public void Top_up_reference_has_the_date_and_a_random_part()
    {
        var topUp = TopUp.ByCard(Guid.NewGuid(), 500m, _now);

        Assert.Matches("^TU-20261214-[0-9A-F]{10}$", topUp.Reference);
        Assert.Equal(TopUpMethod.Card, topUp.Method);
    }
}
