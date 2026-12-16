using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PayLink.SharedKernel.Messaging;

namespace PayLink.SharedKernel.Tests;

/// <summary>
/// Runs the real in-process bus (queue + background dispatcher) inside a DI container.
/// </summary>
public sealed class InProcessEventBusTests : IAsyncLifetime
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(5);

    private readonly Recorder _recorder = new();
    private ServiceProvider _provider = null!;
    private IHostedService _dispatcher = null!;

    private IEventBus Bus => _provider.GetRequiredService<IEventBus>();

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_recorder);
        services.AddInProcessEventBus();
        services.AddIntegrationEventHandler<SomethingHappened, FailingHandler>();
        services.AddIntegrationEventHandler<SomethingHappened, RecordingHandler>();
        services.AddIntegrationEventHandler<SomethingHappened, BlockingHandler>();

        _provider = services.BuildServiceProvider();
        _dispatcher = _provider.GetServices<IHostedService>().Single();
        await _dispatcher.StartAsync(CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        _recorder.Gate.TrySetResult();
        await _dispatcher.StopAsync(CancellationToken.None);
        await _provider.DisposeAsync();
    }

    [Fact]
    public async Task Published_event_reaches_its_handler()
    {
        _recorder.Gate.SetResult();
        var published = new SomethingHappened("hello");

        await Bus.PublishAsync(published);

        var received = await _recorder.Received.Task.WaitAsync(_timeout);
        Assert.Equal(published.EventId, received.EventId);
    }

    [Fact]
    public async Task A_failing_handler_does_not_stop_the_other_handlers()
    {
        // FailingHandler is registered first and always throws; RecordingHandler must still run.
        _recorder.Gate.SetResult();

        await Bus.PublishAsync(new SomethingHappened("hello"));

        var received = await _recorder.Received.Task.WaitAsync(_timeout);
        Assert.Equal("hello", received.Text);
        Assert.True(_recorder.FailingHandlerCalled);
    }

    [Fact]
    public async Task Publishing_does_not_wait_for_handlers()
    {
        // BlockingHandler waits on the gate, which stays closed: publish must still return at once.
        var publish = Bus.PublishAsync(new SomethingHappened("hello")).AsTask();

        await publish.WaitAsync(_timeout);
        Assert.True(publish.IsCompletedSuccessfully);
    }

    private sealed record SomethingHappened(string Text) : IntegrationEvent;

    private sealed class Recorder
    {
        public TaskCompletionSource<SomethingHappened> Received { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool FailingHandlerCalled { get; set; }
    }

    private sealed class FailingHandler(Recorder recorder) : IIntegrationEventHandler<SomethingHappened>
    {
        public Task HandleAsync(SomethingHappened integrationEvent, CancellationToken cancellationToken)
        {
            recorder.FailingHandlerCalled = true;
            throw new InvalidOperationException("SMS provider is down");
        }
    }

    private sealed class RecordingHandler(Recorder recorder) : IIntegrationEventHandler<SomethingHappened>
    {
        public Task HandleAsync(SomethingHappened integrationEvent, CancellationToken cancellationToken)
        {
            recorder.Received.TrySetResult(integrationEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class BlockingHandler(Recorder recorder) : IIntegrationEventHandler<SomethingHappened>
    {
        public Task HandleAsync(SomethingHappened integrationEvent, CancellationToken cancellationToken) =>
            recorder.Gate.Task.WaitAsync(cancellationToken);
    }
}
