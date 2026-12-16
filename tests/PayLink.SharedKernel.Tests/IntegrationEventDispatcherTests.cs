using Microsoft.Extensions.DependencyInjection;
using PayLink.SharedKernel.Messaging;

namespace PayLink.SharedKernel.Tests;

/// <summary>
/// ADR-004: the outbox relay hands each saved event to the dispatcher and marks it sent only when every
/// handler has finished. So, unlike publishing, dispatching waits, and it says which handlers failed.
/// </summary>
public sealed class IntegrationEventDispatcherTests : IAsyncLifetime
{
    private readonly Calls _calls = new();
    private ServiceProvider _provider = null!;

    private IIntegrationEventDispatcher Dispatcher => _provider.GetRequiredService<IIntegrationEventDispatcher>();

    public Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_calls);
        services.AddInProcessEventBus();
        services.AddIntegrationEventHandler<OrderShipped, BrokenHandler>();
        services.AddIntegrationEventHandler<OrderShipped, SlowHandler>();
        _provider = services.BuildServiceProvider();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _provider.DisposeAsync();

    [Fact]
    public async Task Dispatching_waits_until_every_handler_has_finished()
    {
        await Dispatcher.DispatchAsync(new OrderShipped("A-1"), CancellationToken.None);

        Assert.Equal(["broken", "slow finished"], _calls.Log);
    }

    [Fact]
    public async Task A_failing_handler_is_reported_and_the_others_still_run()
    {
        var result = await Dispatcher.DispatchAsync(new OrderShipped("A-1"), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(2, result.Handlers);
        Assert.Equal([nameof(BrokenHandler)], result.FailedHandlers);
        Assert.Contains("slow finished", _calls.Log);
    }

    [Fact]
    public async Task An_event_nobody_listens_to_is_dispatched_successfully()
    {
        var result = await Dispatcher.DispatchAsync(new NobodyCares(), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.Handlers);
    }

    private sealed record OrderShipped(string OrderId) : IntegrationEvent;

    private sealed record NobodyCares : IntegrationEvent;

    private sealed class Calls
    {
        public List<string> Log { get; } = [];
    }

    private sealed class BrokenHandler(Calls calls) : IIntegrationEventHandler<OrderShipped>
    {
        public Task HandleAsync(OrderShipped integrationEvent, CancellationToken cancellationToken)
        {
            calls.Log.Add("broken");
            throw new InvalidOperationException("SMS provider is down");
        }
    }

    private sealed class SlowHandler(Calls calls) : IIntegrationEventHandler<OrderShipped>
    {
        public async Task HandleAsync(OrderShipped integrationEvent, CancellationToken cancellationToken)
        {
            await Task.Delay(50, cancellationToken);
            calls.Log.Add("slow finished");
        }
    }
}
