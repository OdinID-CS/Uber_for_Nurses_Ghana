using System.Threading.Channels;
using Nurses.Api.Streaming.Contracts;

namespace Nurses.Api.Streaming.Dispatching;

public interface IShiftDispatchQueue
{
    ValueTask EnqueueAsync(ShiftDispatchCommand command, CancellationToken cancellationToken);
    IAsyncEnumerable<ShiftDispatchCommand> ReadAllAsync(CancellationToken cancellationToken);
}

public sealed class ShiftDispatchQueue : IShiftDispatchQueue
{
    private readonly Channel<ShiftDispatchCommand> _channel = Channel.CreateBounded<ShiftDispatchCommand>(
        new BoundedChannelOptions(256)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public ValueTask EnqueueAsync(ShiftDispatchCommand command, CancellationToken cancellationToken) =>
        _channel.Writer.WriteAsync(command, cancellationToken);

    public IAsyncEnumerable<ShiftDispatchCommand> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}
