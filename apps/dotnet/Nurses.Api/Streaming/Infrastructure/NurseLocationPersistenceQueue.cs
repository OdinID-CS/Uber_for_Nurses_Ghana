using System.Threading.Channels;
using Nurses.Api.Streaming.Contracts;

namespace Nurses.Api.Streaming.Infrastructure;

public interface INurseLocationPersistenceQueue
{
    ValueTask EnqueueAsync(NurseLocationUpdate update, CancellationToken cancellationToken);
    IAsyncEnumerable<NurseLocationUpdate> ReadAllAsync(CancellationToken cancellationToken);
}

public sealed class NurseLocationPersistenceQueue : INurseLocationPersistenceQueue
{
    private readonly Channel<NurseLocationUpdate> _channel = Channel.CreateBounded<NurseLocationUpdate>(
        new BoundedChannelOptions(2_048)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public ValueTask EnqueueAsync(NurseLocationUpdate update, CancellationToken cancellationToken) =>
        _channel.Writer.WriteAsync(update, cancellationToken);

    public IAsyncEnumerable<NurseLocationUpdate> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}
