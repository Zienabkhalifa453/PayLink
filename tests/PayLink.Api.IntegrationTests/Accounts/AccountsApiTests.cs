using System.Net;
using System.Net.Http.Json;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Contracts.Accounts;
using PayLink.Modules.Accounts.Application;
using PayLink.Modules.Accounts.Domain;

namespace PayLink.Api.IntegrationTests.Accounts;

/// <summary>Epic E1 through the real HTTP API and a real MySQL: user stories US-1.01 to US-1.07.</summary>
[Collection(MySqlCollection.Name)]
public sealed class AccountsApiTests(MySqlApiFactory factory)
{
    // --- US-1.01 Customer registers ---------------------------------------------

    [Fact]
    public async Task Customer_registers_with_a_basic_account_and_an_empty_wallet()
    {
        var (sara, client) = await factory.NewCustomerAsync();

        Assert.Equal(VerificationLevel.Basic, sara.VerificationLevel);
        Assert.Equal("CUSTOMER", sara.Role);
        Assert.Equal(new WalletBalance(sara.Id, 0m, 0m, "EGP"), await client.BalanceAsync());
    }

    [Fact]
    public async Task Registering_a_phone_twice_is_refused()
    {
        var anonymous = factory.CreateClient();
        var sara = await anonymous.RegisterCustomerAsync();

        var again = await anonymous.PostAsJsonAsync(
            new Uri("/api/accounts/register", UriKind.Relative), new { phone = sara.Phone, name = "Other", password = TestApi.Password });

        await again.ShouldFailWithAsync(HttpStatusCode.Conflict, "PHONE_ALREADY_REGISTERED");
    }

    [Theory]
    [InlineData(null, "Sara", "Secret#2026", "phone")]
    [InlineData("01512345678", null, "Secret#2026", "name")]
    [InlineData("01512345679", "Sara", null, "password")]
    public async Task A_missing_field_is_refused_naming_the_field(string? phone, string? name, string? password, string field)
    {
        var response = await factory.CreateClient().PostAsJsonAsync(
            new Uri("/api/accounts/register", UriKind.Relative), new { phone, name, password });

        await response.ShouldFailWithAsync(HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.Contains(field, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wrong_password_is_refused()
    {
        var sara = await factory.CreateClient().RegisterCustomerAsync();

        var response = await factory.CreateClient().PostAsJsonAsync(
            new Uri("/api/accounts/login", UriKind.Relative), new { phone = sara.Phone, password = "not-her-password" });

        await response.ShouldFailWithAsync(HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
    }

    [Fact]
    public async Task Wallet_needs_a_login()
    {
        var response = await factory.CreateClient().GetAsync(new Uri("/api/accounts/me/wallet", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // --- US-1.03 Balance: own wallet only ---------------------------------------

    [Fact]
    public async Task Customer_cannot_see_another_customers_wallet_but_support_can()
    {
        var (sara, _) = await factory.NewCustomerAsync();
        var (_, omar) = await factory.NewCustomerAsync("Omar");

        var response = await omar.GetAsync(new Uri($"/api/accounts/{sara.Id}/wallet", UriKind.Relative));
        await response.ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");

        var support = await factory.LoginAsSupportAsync();
        Assert.Equal(0m, (await support.BalanceAsync(sara.Id)).Available);
    }

    // --- US-1.05 Card top-up ----------------------------------------------------

    [Fact]
    public async Task Card_top_up_credits_the_wallet_without_a_fee()
    {
        var (sara, client) = await factory.NewCustomerAsync();

        var response = await client.CardTopUpAsync(500.00m);

        await response.ShouldBeAsync(HttpStatusCode.OK);
        var receipt = await response.ReadAsync<TopUpReceipt>();
        Assert.Equal(500.00m, receipt.Amount);
        Assert.Equal(500.00m, receipt.AvailableAfter);
        Assert.Equal(new WalletBalance(sara.Id, 500.00m, 0m, "EGP"), await client.BalanceAsync());

        var entries = await client.GetFromJsonAsync<List<LedgerLine>>(
            new Uri($"/api/accounts/{sara.Id}/wallet/entries", UriKind.Relative), TestApi.Json);
        var entry = Assert.Single(entries!);
        Assert.Equal(LedgerEntryType.TopUp, entry.Type);
    }

    [Fact]
    public async Task Repeating_a_top_up_with_the_same_key_credits_the_wallet_once()
    {
        var (_, client) = await factory.NewCustomerAsync();

        var first = await (await client.CardTopUpAsync(500m, key: "K2")).ReadAsync<TopUpReceipt>();
        var second = await client.CardTopUpAsync(500m, key: "K2");

        await second.ShouldBeAsync(HttpStatusCode.OK);
        Assert.Equal(first, await second.ReadAsync<TopUpReceipt>());
        Assert.Equal(500m, (await client.BalanceAsync()).Available);
    }

    [Fact]
    public async Task Same_key_at_the_same_moment_still_credits_once()
    {
        var (_, client) = await factory.NewCustomerAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.CardTopUpAsync(500m, key: "same-key")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var receipts = await Task.WhenAll(responses.Select(r => r.ReadAsync<TopUpReceipt>()));
        Assert.Single(receipts.Select(r => r.TopUpId).Distinct());
        Assert.Equal(500m, (await client.BalanceAsync()).Available);
    }

    [Fact]
    public async Task Same_key_for_a_different_amount_is_refused()
    {
        var (_, client) = await factory.NewCustomerAsync();
        await (await client.CardTopUpAsync(500m, key: "K3")).ShouldBeAsync(HttpStatusCode.OK);

        var response = await client.CardTopUpAsync(700m, key: "K3");

        await response.ShouldFailWithAsync(HttpStatusCode.Conflict, "IDEMPOTENCY_KEY_REUSED");
        Assert.Equal(500m, (await client.BalanceAsync()).Available);
    }

    [Fact]
    public async Task Idempotency_keys_that_differ_only_in_case_are_different_keys()
    {
        // MySQL compares text case-insensitively by default; the key column uses a binary collation.
        var (_, client) = await factory.NewCustomerAsync();

        await (await client.CardTopUpAsync(100m, key: "order-abc")).ShouldBeAsync(HttpStatusCode.OK);
        await (await client.CardTopUpAsync(200m, key: "ORDER-ABC")).ShouldBeAsync(HttpStatusCode.OK);

        Assert.Equal(300m, (await client.BalanceAsync()).Available);
    }

    [Fact]
    public async Task Top_up_without_a_key_is_refused()
    {
        var (_, client) = await factory.NewCustomerAsync();

        var response = await client.SendAsync(
            TestApi.WithKey(HttpMethod.Post, "/api/accounts/me/wallet/top-ups", new { amount = 500m }, key: null));

        await response.ShouldFailWithAsync(HttpStatusCode.BadRequest, "IDEMPOTENCY_KEY_MISSING");
    }

    [Theory]
    [InlineData("4.99", "TOPUP_BELOW_MIN")]
    [InlineData("10000.01", "TOPUP_ABOVE_MAX")]
    public async Task Top_up_outside_5_to_10000_is_refused(string amount, string code)
    {
        var (_, client) = await factory.NewCustomerAsync();

        var response = await client.CardTopUpAsync(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture));

        await response.ShouldFailWithAsync(HttpStatusCode.UnprocessableEntity, code);
    }

    // --- US-1.06 Agent cash top-up ----------------------------------------------

    [Fact]
    public async Task Agent_cash_top_up_moves_money_from_the_agent_to_the_customer()
    {
        var (agent, agentClient) = await factory.NewAgentAsync();
        await (await agentClient.CardTopUpAsync(2_000m)).ShouldBeAsync(HttpStatusCode.OK);
        var (sara, saraClient) = await factory.NewCustomerAsync();

        var response = await agentClient.AgentTopUpAsync(sara.Phone, 500m);

        await response.ShouldBeAsync(HttpStatusCode.OK);
        Assert.Equal(1_500m, (await agentClient.BalanceAsync()).Available);
        Assert.Equal(500m, (await saraClient.BalanceAsync()).Available);
        Assert.Equal(TopUpMethod.AgentCash, (await response.ReadAsync<TopUpReceipt>()).Method);
        _ = agent;
    }

    [Fact]
    public async Task Agent_without_enough_money_is_refused()
    {
        var (_, agentClient) = await factory.NewAgentAsync();
        await (await agentClient.CardTopUpAsync(300m)).ShouldBeAsync(HttpStatusCode.OK);
        var (sara, saraClient) = await factory.NewCustomerAsync();

        var response = await agentClient.AgentTopUpAsync(sara.Phone, 500m);

        await response.ShouldFailWithAsync(HttpStatusCode.UnprocessableEntity, "INSUFFICIENT_FUNDS");
        Assert.Equal(300m, (await agentClient.BalanceAsync()).Available);
        Assert.Equal(0m, (await saraClient.BalanceAsync()).Available);
    }

    [Fact]
    public async Task Agent_top_up_for_an_unregistered_phone_is_refused()
    {
        var (_, agentClient) = await factory.NewAgentAsync();

        var response = await agentClient.AgentTopUpAsync(TestApi.NewPhone(), 100m);

        await response.ShouldFailWithAsync(HttpStatusCode.NotFound, "CUSTOMER_NOT_FOUND");
    }

    [Fact]
    public async Task Customers_cannot_use_the_agent_top_up()
    {
        var (_, client) = await factory.NewCustomerAsync();

        var response = await client.AgentTopUpAsync(TestApi.NewPhone(), 100m);

        await response.ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    // --- US-1.02 Verification, FR-21 blocks, FR-25 audit -------------------------

    [Fact]
    public async Task Admin_verifies_a_customer_once_and_it_is_audited()
    {
        var (sara, _) = await factory.NewCustomerAsync();
        var admin = await factory.LoginAsAdminAsync();
        var verifyUrl = new Uri($"/api/accounts/{sara.Id}/verify", UriKind.Relative);

        var response = await admin.PostAsJsonAsync(verifyUrl, new { reason = "ID checked at the branch" });

        await response.ShouldBeAsync(HttpStatusCode.OK);
        Assert.Equal(VerificationLevel.Verified, (await response.ReadAsync<UserProfile>()).VerificationLevel);

        var audit = await admin.GetFromJsonAsync<List<AuditLine>>(
            new Uri($"/api/accounts/audit?subjectId={sara.Id}", UriKind.Relative), TestApi.Json);
        var record = Assert.Single(audit!);
        Assert.Equal("CUSTOMER_VERIFIED", record.Action);
        Assert.Equal("ID checked at the branch", record.Reason);
        Assert.NotNull(record.ActorId);

        var again = await admin.PostAsJsonAsync(verifyUrl, new { reason = "again" });
        await again.ShouldFailWithAsync(HttpStatusCode.Conflict, "ALREADY_VERIFIED");
    }

    [Fact]
    public async Task Support_cannot_verify_a_customer()
    {
        var (sara, _) = await factory.NewCustomerAsync();
        var support = await factory.LoginAsSupportAsync();

        var response = await support.PostAsJsonAsync(
            new Uri($"/api/accounts/{sara.Id}/verify", UriKind.Relative), new { reason = "trying" });

        await response.ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task Blocked_customer_cannot_top_up_but_still_sees_the_balance_until_unblocked()
    {
        var (sara, client) = await factory.NewCustomerAsync();
        var support = await factory.LoginAsSupportAsync();

        await (await support.PostAsJsonAsync(
            new Uri($"/api/accounts/{sara.Id}/block", UriKind.Relative), new { reason = "Suspicious activity" }))
            .ShouldBeAsync(HttpStatusCode.OK);

        await (await client.CardTopUpAsync(100m)).ShouldFailWithAsync(HttpStatusCode.UnprocessableEntity, "ACCOUNT_BLOCKED");
        Assert.Equal(0m, (await client.BalanceAsync()).Available); // D-18: balance still allowed

        await (await support.PostAsJsonAsync(
            new Uri($"/api/accounts/{sara.Id}/unblock", UriKind.Relative), new { reason = "Customer called, verified" }))
            .ShouldBeAsync(HttpStatusCode.OK);

        await (await client.CardTopUpAsync(100m)).ShouldBeAsync(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_customer_has_at_most_one_active_block_but_can_be_blocked_again_after_unblocking()
    {
        var (sara, _) = await factory.NewCustomerAsync();
        var support = await factory.LoginAsSupportAsync();
        var block = new Uri($"/api/accounts/{sara.Id}/block", UriKind.Relative);
        var unblock = new Uri($"/api/accounts/{sara.Id}/unblock", UriKind.Relative);

        // Two staff members block at the same moment: the unique index lets exactly one through.
        var racing = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => support.PostAsJsonAsync(block, new { reason = "Fraud report" })));
        Assert.Single(racing, r => r.StatusCode == HttpStatusCode.OK);
        await racing.Single(r => r.StatusCode != HttpStatusCode.OK).ShouldFailWithAsync(HttpStatusCode.Conflict, "ALREADY_BLOCKED");

        // Lifted blocks stay in the table as history and do not stop a new block.
        await (await support.PostAsJsonAsync(unblock, new { reason = "Verified" })).ShouldBeAsync(HttpStatusCode.OK);
        await (await support.PostAsJsonAsync(block, new { reason = "Second report" })).ShouldBeAsync(HttpStatusCode.OK);
        await (await support.PostAsJsonAsync(unblock, new { reason = "Verified again" })).ShouldBeAsync(HttpStatusCode.OK);
        await (await support.PostAsJsonAsync(block, new { reason = "Third report" })).ShouldBeAsync(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Support_corrects_a_wallet_with_an_audited_adjustment()
    {
        var (sara, client) = await factory.NewCustomerAsync();
        await (await client.CardTopUpAsync(100m)).ShouldBeAsync(HttpStatusCode.OK);
        var support = await factory.LoginAsSupportAsync();

        var response = await support.SendAsync(TestApi.WithKey(
            HttpMethod.Post, $"/api/accounts/{sara.Id}/wallet/adjustments", new { amount = -20m, reason = "Duplicate card credit" }, "ADJ-1"));

        await response.ShouldBeAsync(HttpStatusCode.OK);
        Assert.Equal(80m, (await client.BalanceAsync()).Available);

        var audit = await support.GetFromJsonAsync<List<AuditLine>>(
            new Uri($"/api/accounts/audit?subjectId={sara.Id}", UriKind.Relative), TestApi.Json);
        Assert.Contains(audit!, a => a.Action == "WALLET_ADJUSTED" && a.Reason == "Duplicate card credit");
    }
}
