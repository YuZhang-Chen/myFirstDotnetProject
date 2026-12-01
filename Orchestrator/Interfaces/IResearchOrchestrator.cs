namespace myFirstDotnetProject.Orchestrator.Interfaces;

public interface IResearchOrchestrator
{
    Task ExecuteAsync(int sessionId, CancellationToken cancellationToken = default);
}
