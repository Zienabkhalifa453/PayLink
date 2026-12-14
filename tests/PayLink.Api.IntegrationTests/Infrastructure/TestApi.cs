using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using PayLink.Modules.Accounts.Application;

namespace PayLink.Api.IntegrationTests.Infrastructure;

/// <summary>Small helpers so the tests read like the user stories.</summary>
public static class TestApi
{
    public const string AdminPhone = "01000000001";
    public const string AdminPassword = "Admin#2026";
    public const string SupportPhone = "01000000002";
    public const string SupportPassword = "Support#2026";
    public const string Password = "Secret#2026";

    private static int _phoneCounter;

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>A phone number no other test uses: 015 + 8 digits.</summary>
    public static string NewPhone() => $"015{Random.Shared.Next(10, 99)}{Interlocked.Increment(ref _phoneCounter):D6}";

    public static async Task<UserProfile> RegisterCustomerAsync(this HttpClient anonymous, string? phone = null, string name = "Sara")
    {
        var response = await anonymous.PostAsJsonAsync("/api/accounts/register", new { phone = phone ?? NewPhone(), name, password = Password });
        await response.ShouldBeAsync(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<UserProfile>(Json))!;
    }

    /// <summary>A client logged in as this user.</summary>
    public static async Task<HttpClient> LoginAsync(this PostgresApiFactory factory, string phone, string password = Password)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/accounts/login", new { phone, password });
        await response.ShouldBeAsync(HttpStatusCode.OK);
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    public static Task<HttpClient> LoginAsAdminAsync(this PostgresApiFactory factory) => factory.LoginAsync(AdminPhone, AdminPassword);

    public static Task<HttpClient> LoginAsSupportAsync(this PostgresApiFactory factory) => factory.LoginAsync(SupportPhone, SupportPassword);

    /// <summary>Registers a new customer and returns a client logged in as them.</summary>
    public static async Task<(UserProfile Customer, HttpClient Client)> NewCustomerAsync(this PostgresApiFactory factory, string name = "Sara")
    {
        ArgumentNullException.ThrowIfNull(factory);
        var customer = await factory.CreateClient().RegisterCustomerAsync(name: name);
        return (customer, await factory.LoginAsync(customer.Phone));
    }

    /// <summary>An admin opens an agent account; returns a client logged in as the agent.</summary>
    public static async Task<(UserProfile Agent, HttpClient Client)> NewAgentAsync(this PostgresApiFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var admin = await factory.LoginAsAdminAsync();
        var response = await admin.PostAsJsonAsync(
            "/api/accounts/agents", new { phone = NewPhone(), name = "Ahmed", password = Password, shopName = "Ahmed Mobile Shop" });
        await response.ShouldBeAsync(HttpStatusCode.Created);
        var agent = (await response.Content.ReadFromJsonAsync<UserProfile>(Json))!;
        return (agent, await factory.LoginAsync(agent.Phone));
    }

    public static Task<HttpResponseMessage> CardTopUpAsync(this HttpClient client, decimal amount, string? key = null) =>
        client.SendAsync(WithKey(HttpMethod.Post, "/api/accounts/me/wallet/top-ups", new { amount }, key ?? Guid.NewGuid().ToString()));

    public static Task<HttpResponseMessage> AgentTopUpAsync(this HttpClient agent, string customerPhone, decimal amount, string? key = null) =>
        agent.SendAsync(WithKey(HttpMethod.Post, "/api/accounts/agent/top-ups", new { customerPhone, amount }, key ?? Guid.NewGuid().ToString()));

    public static async Task<WalletBalance> BalanceAsync(this HttpClient client, Guid? userId = null)
    {
        var response = await client.GetAsync(new Uri(userId is null ? "/api/accounts/me/wallet" : $"/api/accounts/{userId}/wallet", UriKind.Relative));
        await response.ShouldBeAsync(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<WalletBalance>(Json))!;
    }

    public static HttpRequestMessage WithKey(HttpMethod method, string url, object body, string? key)
    {
        var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return request;
    }

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    /// <summary>Asserts the status, showing the response body when it is wrong.</summary>
    public static async Task ShouldBeAsync(this HttpResponseMessage response, HttpStatusCode expected)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (response.StatusCode != expected)
        {
            Assert.Fail($"Expected {(int)expected} {expected} but got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }
    }

    /// <summary>Asserts an error response: its status and its code (the "code" field of the problem body).</summary>
    public static async Task ShouldFailWithAsync(this HttpResponseMessage response, HttpStatusCode status, string code)
    {
        await response.ShouldBeAsync(status);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
    }
}
