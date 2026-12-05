using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Journey.Api.Jobs;

/// <summary>Fans job updates out to every open progress stream (/api/jobs/stream).</summary>
public sealed class JobHub
{
    private readonly ConcurrentDictionary<Guid, Channel<JobDto>> _subscribers = new();

    public (Guid Id, ChannelReader<JobDto> Reader) Subscribe()
    {
        // A slow tab must never hold up an import: keep only the newest updates.
        var channel = Channel.CreateBounded<JobDto>(new BoundedChannelOptions(64)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
        var id = Guid.NewGuid();
        _subscribers[id] = channel;
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        if (_subscribers.TryRemove(id, out var channel))
        {
            channel.Writer.TryComplete();
        }
    }

    public void Publish(JobDto job)
    {
        foreach (var channel in _subscribers.Values)
        {
            channel.Writer.TryWrite(job);
        }
    }
}
