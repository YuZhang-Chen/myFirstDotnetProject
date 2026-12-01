namespace myFirstDotnetProject.Orchestrator.Interfaces;

public interface IResearchTaskQueue
{
    ValueTask EnqueueAsync(int sessionId, CancellationToken cancellationToken = default);

    ValueTask<int> DequeueAsync(CancellationToken cancellationToken);
}
