using myFirstDotnetProject.Orchestrator;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class ResearchTaskQueueTests
{
    [Fact]
    public async Task EnqueueAndDequeue_ShouldPreserveFifoOrder()
    {
        var queue = new ResearchTaskQueue();

        await queue.EnqueueAsync(10);
        await queue.EnqueueAsync(25);
        await queue.EnqueueAsync(42);

        Assert.Equal(10, await queue.DequeueAsync(CancellationToken.None));
        Assert.Equal(25, await queue.DequeueAsync(CancellationToken.None));
        Assert.Equal(42, await queue.DequeueAsync(CancellationToken.None));
    }

    [Fact]
    public async Task EnqueueAsync_WhenNonPositiveSessionId_ShouldThrowArgumentOutOfRangeException()
    {
        var queue = new ResearchTaskQueue();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => queue.EnqueueAsync(0).AsTask());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => queue.EnqueueAsync(-5).AsTask());
    }
}
