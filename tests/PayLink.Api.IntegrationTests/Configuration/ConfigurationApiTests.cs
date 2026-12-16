using System.Net;
using System.Net.Http.Json;
using PayLink.Api.IntegrationTests.Infrastructure;
using PayLink.Modules.Payments.Domain;

namespace PayLink.Api.IntegrationTests.Configuration;

/// <summary>
/// US-11.01 (FR-24, NFR-08): an admin changes fee and limit values (requirements Appendix A keys) while the API runs.
/// Each change is a new version with who, when and why; it applies to new Quotes and payments without a restart.
/// Every test puts the values it changed back, because all tests share one API.
/// </summary>
[Collection(MySqlCollection.Name)]
public sealed class ConfigurationApiTests(MySqlApiFactory factory)
{
    private const string ElectricityFee = "fees.electricity.fixed";

    [Fact]
    public async Task A_new_fee_applies_to_new_quotes_at_once_and_is_versioned()
    {
        // AC1: 2.50 -> 3.00, no restart; the version records who and when.
        var admin = await factory.LoginAsAdminAsync();
        var adminId = (await admin.GetFromJsonAsync<IdView>("/api/accounts/me", TestApi.Json))!.Id;
        var (_, sara) = await factory.NewCustomerAsync();
        var before = await admin.SettingAsync(ElectricityFee);
        Assert.Equal("2.50", before.Value);

        var changed = await admin.SetAsync(ElectricityFee, "3.00", "Fee review December");
        try
        {
            Assert.Equal((ElectricityFee, "3.00", adminId), (changed.Key, changed.Value, changed.ChangedBy));
            Assert.True(changed.Version > before.Version);
            Assert.True(changed.ChangedAt > DateTimeOffset.UtcNow.AddMinutes(-1));
            Assert.Equal((3.00m, 353.00m), Fee(await sara.QuoteElectricityAsync()));

            var versions = await admin.GetFromJsonAsync<List<SettingVersionView>>($"/api/configuration/{ElectricityFee}/versions", TestApi.Json);
            var latest = versions![0];
            Assert.Equal(("3.00", "2.50", adminId, "Fee review December"), (latest.Value, latest.PreviousValue, latest.ChangedBy, latest.Reason));
        }
        finally
        {
            await admin.SetAsync(ElectricityFee, "2.50", "Test: put back");
        }

        Assert.Equal((2.50m, 352.50m), Fee(await sara.QuoteElectricityAsync()));
    }

    [Fact]
    public async Task A_quote_issued_before_the_change_keeps_its_fee()
    {
        // AC2: the Quote said 2.50, so Sara pays 352.50 even after the fee became 3.00 (D-03).
        var admin = await factory.LoginAsAdminAsync();
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        var quote = await sara.QuoteElectricityAsync();

        await admin.SetAsync(ElectricityFee, "3.00", "Fee review December");
        try
        {
            var paid = await sara.PayExpectingAsync(quote.QuoteId, HttpStatusCode.OK);

            Assert.Equal(PaymentStatus.Completed, paid.Status);
            Assert.Equal(2.50m, (await sara.GetPaymentAsync(paid.PaymentId)).Fee);
            Assert.Equal(47.50m, (await sara.BalanceAsync()).Available);
        }
        finally
        {
            await admin.SetAsync(ElectricityFee, "2.50", "Test: put back");
        }
    }

    [Theory]
    [InlineData(ElectricityFee, "-1.00")] // A negative fee.
    [InlineData(ElectricityFee, "abc")] // Not a number.
    [InlineData("limits.daily.basic", "40000.00")] // Above limits.daily.verified (30,000.00).
    [InlineData("limits.payment.min", "20000.00")] // Above limits.payment.max (10,000.00).
    [InlineData("commission.agent.rate", "1.50")] // More than the whole fee.
    [InlineData("fraud.velocity.max_payments", "0")]
    public async Task An_invalid_value_is_refused_and_the_old_value_stays(string key, string value)
    {
        // AC3.
        var admin = await factory.LoginAsAdminAsync();
        var before = await admin.SettingAsync(key);

        var response = await admin.PutAsJsonAsync($"/api/configuration/{key}", new { value, reason = "Test" });

        await response.ShouldFailWithAsync(HttpStatusCode.BadRequest, "CONFIG_INVALID");
        Assert.Equal((before.Value, before.Version), ValueOf(await admin.SettingAsync(key)));
    }

    [Fact]
    public async Task A_daily_limit_change_applies_to_the_next_payment()
    {
        // NFR-08: limits too, not only fees. 352.50 is over a 300.00 daily limit.
        var admin = await factory.LoginAsAdminAsync();
        var (_, sara) = await factory.NewCustomerWithAsync(400m);
        await admin.SetAsync("limits.daily.basic", "300.00", "Test: lower limit");
        try
        {
            var refused = await sara.PayExpectingAsync((await sara.QuoteElectricityAsync()).QuoteId, HttpStatusCode.UnprocessableEntity);

            Assert.Equal("DAILY_LIMIT_EXCEEDED", refused.Code);
        }
        finally
        {
            await admin.SetAsync("limits.daily.basic", "5000.00", "Test: put back");
        }
    }

    [Fact]
    public async Task Admins_see_the_keys_and_every_change_is_audited()
    {
        var admin = await factory.LoginAsAdminAsync();
        var settings = await admin.GetFromJsonAsync<List<SettingView>>("/api/configuration", TestApi.Json);
        Assert.Contains(settings!, s => s.Key == ElectricityFee);
        Assert.Contains(settings!, s => s.Key == "limits.daily.verified" && s.Value == "30000.00");

        await admin.SetAsync("quote.ttl_minutes", "20", "Test: longer quotes");
        await admin.SetAsync("quote.ttl_minutes", "15", "Test: put back");

        var audit = await admin.GetFromJsonAsync<List<AuditView>>("/api/accounts/audit?take=50", TestApi.Json);
        Assert.Contains(audit!, a => a.Action == "CONFIG_CHANGED" && a.Details!.Contains("quote.ttl_minutes", StringComparison.Ordinal));
        await (await admin.GetAsync(new Uri("/api/configuration/no.such.key", UriKind.Relative)))
            .ShouldFailWithAsync(HttpStatusCode.NotFound, "CONFIG_KEY_NOT_FOUND");
    }

    [Fact]
    public async Task Support_cannot_change_a_value()
    {
        // AC4 (D-21).
        var support = await factory.LoginAsSupportAsync();

        var response = await support.PutAsJsonAsync($"/api/configuration/{ElectricityFee}", new { value = "0.00", reason = "Test" });

        await response.ShouldFailWithAsync(HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    private static (decimal Fee, decimal Total) Fee(PayLink.Modules.Payments.Application.QuoteView quote) => (quote.Fee, quote.Total);

    private static (string Value, int Version) ValueOf(SettingView setting) => (setting.Value, setting.Version);
}

/// <param name="Version">0 while the value still comes from appsettings.json.</param>
public sealed record SettingView(string Key, string Value, int Version, Guid? ChangedBy, DateTimeOffset? ChangedAt);

public sealed record SettingVersionView(string Key, int Version, string Value, string PreviousValue, Guid ChangedBy, DateTimeOffset ChangedAt, string Reason);

public sealed record IdView(Guid Id);

public sealed record AuditView(Guid Id, Guid? ActorId, string Action, string Reason, string? Details, DateTimeOffset At);

public static class ConfigurationApi
{
    public static async Task<SettingView> SettingAsync(this HttpClient admin, string key)
    {
        var response = await admin.GetAsync(new Uri($"/api/configuration/{key}", UriKind.Relative));
        await response.ShouldBeAsync(HttpStatusCode.OK);
        return await response.ReadAsync<SettingView>();
    }

    public static async Task<SettingView> SetAsync(this HttpClient admin, string key, string value, string reason)
    {
        var response = await admin.PutAsJsonAsync($"/api/configuration/{key}", new { value, reason });
        await response.ShouldBeAsync(HttpStatusCode.OK);
        return await response.ReadAsync<SettingView>();
    }
}
