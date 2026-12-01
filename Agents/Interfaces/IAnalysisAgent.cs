using myFirstDotnetProject.Agents.Models;

namespace myFirstDotnetProject.Agents.Interfaces;

public interface IAnalysisAgent
{
    Task<AnalysisResult> AnalyzeAsync(
        ResearchPlan plan,
        ResearchCollectionResult collection,
        CancellationToken cancellationToken = default);
}
