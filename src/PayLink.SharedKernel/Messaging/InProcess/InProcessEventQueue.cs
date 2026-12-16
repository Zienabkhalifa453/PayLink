using System.Threading.Channels;

namespace PayLink.SharedKernel.Messaging.InProcess;

/// <summary>
/// The in-memory queue between publishers and the dispatcher (one per process).
/// Unbounded: publishing never waits. Events still in the queue are lost if the process
/// stops; ADR-004 records this trade-off, the outbox that removes it for payment events, and the broker option.
/// </summary>
internal sealed class InProcessEventQueue
{
    private readonly Channel<IIntegrationEvent> _channel =
        Channel.CreateUnbounded<IIntegrationEvent>(new UnboundedChannelOptions { SingleReader = true });

    public ChannelWriter<IIntegrationEvent> Writer => _channel.Writer;

    public ChannelReader<IIntegrationEvent> Reader => _channel.Reader;
}
