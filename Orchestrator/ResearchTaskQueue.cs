using System.Threading.Channels;
using myFirstDotnetProject.Orchestrator.Interfaces;

namespace myFirstDotnetProject.Orchestrator;

public class ResearchTaskQueue : IResearchTaskQueue
{
    private readonly Channel<int> _channel = Channel.CreateUnbounded<int>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false
    });

    public ValueTask EnqueueAsync(int sessionId, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sessionId);
        return _channel.Writer.WriteAsync(sessionId, cancellationToken);
    }

    public ValueTask<int> DequeueAsync(CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAsync(cancellationToken);
    }
}
