namespace PayLink.MockBillers;

/// <summary>
/// Mock biller servers for local runs, the load test and PayLink's integration tests (brief §2.4).
/// Each biller speaks its own protocol, and the customer's number picks a scenario, so every hard case
/// can be reproduced on demand: GET / lists them.
/// Test infrastructure only: it must not reference any PayLink project.
/// </summary>
public sealed class MockBillersApp
{
    // Only static members; a class (not static) so tests can host it with WebApplicationFactory<MockBillersApp>.
    private MockBillersApp()
    {
    }

    public static void Main(string[] args) => Build(args).Run();

    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddOptions<MockOptions>().Bind(builder.Configuration.GetSection(MockOptions.SectionName));
        builder.Services.AddSingleton<MockPaymentStore>();
        builder.Services.AddHttpClient(TopUpNetApi.CallbackClient);

        var app = builder.Build();

        app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }));
        app.MapGet("/", () => Results.Ok(new
        {
            service = "PayLink Mock Billers",
            billers = new object[] { ElectroCoApi.Description, ElectroCoV2Api.Description, AquaCoApi.Description, TopUpNetApi.Description },
            notifications = NotificationProvidersApi.Description,
        }));

        app.MapElectroCo();
        app.MapElectroCoV2();
        app.MapAquaCo();
        app.MapTopUpNet();
        app.MapNotificationProviders();
        return app;
    }
}
