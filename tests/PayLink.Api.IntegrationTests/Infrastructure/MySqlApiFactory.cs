using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PayLink.MockBillers;
using PayLink.Modules.BillerIntegration.Adapters;
using Testcontainers.MySql;

namespace PayLink.Api.IntegrationTests.Infrastructure;

/// <summary>
/// The real API against a real, throwaway MySQL 8.4, set up like the docker-compose database:
/// same image, same server option, same init script (the app user has no DROP privilege).
/// The container starts once for all database tests; the API migrates it and seeds the
/// demo admin and support users from appsettings.Development.json at startup.
/// The mock billers run in memory: the API calls them, and TopUpNet's callbacks come back to the API.
/// Each test registers its own customers with fresh phone numbers, so tests do not interfere.
/// </summary>
public sealed class MySqlApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>Where the in-memory TopUpNet sends its callbacks: this API.</summary>
    public const string CallbackUrl = "http://localhost/api/biller-integration/callbacks/topupnet";

    public const string CallbackSecret = "integration-test-callback-secret";

    /// <summary>The live timeout in the tests: 2 s instead of 10 s, so hard case #2 takes seconds.</summary>
    public const int LiveTimeoutSeconds = 2;

    private const string InitScript = "01-app-user-privileges.sh";

    private readonly MySqlContainer _mysql = new MySqlBuilder("mysql:8.4")
        .WithDatabase("paylink")
        .WithUsername("paylink")
        .WithPassword("paylink_test")
        .WithCommand("--log-bin-trust-function-creators=ON")
        .WithResourceMapping(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "mysql-init", InitScript)),
            FilePath.Of($"/docker-entrypoint-initdb.d/{InitScript}"))
        .Build();

    private readonly MockBillersFactory _billers;

    public MySqlApiFactory()
    {
        _billers = new MockBillersFactory(this);
    }

    /// <summary>Connects as the app user, like the API.</summary>
    public string ConnectionString => _mysql.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _mysql.StartAsync();

        // Start the API now, so the migrations run before the first test.
        _ = Server;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await _billers.DisposeAsync();
        await _mysql.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseSetting("ConnectionStrings:PayLink", _mysql.GetConnectionString());
        builder.UseSetting("Database:MigrateOnStartup", "true");

        builder.UseSetting("Billers:LiveTimeoutSeconds", LiveTimeoutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("Billers:LateAnswerWaitSeconds", "10");
        builder.UseSetting("Billers:TopUpNet:CallbackUrl", CallbackUrl);
        builder.UseSetting("Billers:TopUpNet:CallbackSecret", CallbackSecret);

        // The tests run the follow-up, notification retry and reconciliation rounds themselves.
        builder.UseSetting("Payments:FollowUpPollSeconds", "0");
        builder.UseSetting("Notifications:PollSeconds", "0");
        builder.UseSetting("Reconciliation:PollMinutes", "0");

        builder.ConfigureTestServices(services =>
        {
            // "billers" is the Biller Integration module's HTTP client: send it to the in-memory mocks.
            services.AddHttpClient("billers").ConfigurePrimaryHttpMessageHandler(() => _billers.Server.CreateHandler());

            // "notifications" is the Notifications module's HTTP client: the mock SMS/push provider runs in the same mock app.
            services.AddHttpClient("notifications").ConfigurePrimaryHttpMessageHandler(() => _billers.Server.CreateHandler());

            // Billers that exist only in the tests: a new biller is an adapter plus configuration (hard case #8).
            services.AddSingleton<IBillerAdapter>(new TestBillerAdapter(TestBillerAdapter.NetLink));
            services.AddSingleton<IBillerAdapter>(new TestBillerAdapter(TestBillerAdapter.QuietCo));
        });
    }

    /// <summary>The mock billers, with short delays, sending TopUpNet callbacks to the API under test.</summary>
    private sealed class MockBillersFactory(MySqlApiFactory api) : WebApplicationFactory<MockBillersApp>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Mock:ElectroCoSlowSeconds", "4");
            builder.UseSetting("Mock:AquaCoDelayMilliseconds", "300");
            builder.UseSetting("Mock:TopUpNetCallbackDelayMilliseconds", "200");
            builder.UseSetting("Mock:TopUpNetCallbackSecret", CallbackSecret);
            builder.ConfigureTestServices(services => services
                .AddHttpClient(TopUpNetApi.CallbackClient)
                .ConfigurePrimaryHttpMessageHandler(() => api.Server.CreateHandler()));
        }
    }
}

/// <summary>All database tests share one container and one running API.</summary>
[CollectionDefinition(Name)]
public sealed class MySqlCollection : ICollectionFixture<MySqlApiFactory>
{
    public const string Name = "MySQL";
}
