using myFirstDotnetProject.Agents.Models;

namespace myFirstDotnetProject.Agents.Interfaces;

public interface IResearchAgent
{
    Task<ResearchCollectionResult> CollectAsync(
        ResearchPlan plan,
        CancellationToken cancellationToken = default);
}
