using System.Threading.Channels;

namespace Remind.Messaging;

public sealed class DeliveryQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(256)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = false,
        SingleWriter = false
    });

    public ValueTask EnqueueAsync(Guid reminderId, CancellationToken ct) =>
        _channel.Writer.WriteAsync(reminderId, ct);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct = default) => _channel.Reader.ReadAllAsync(ct);

    public bool TryDequeue(out Guid reminderId) => _channel.Reader.TryRead(out reminderId);

    public int Count => _channel.Reader.Count;
}
