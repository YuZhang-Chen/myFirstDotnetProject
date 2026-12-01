using myFirstDotnetProject.Agents.Models;

namespace myFirstDotnetProject.Agents.Interfaces;

public interface IReportAgent
{
    Task<ReportResult> GenerateReportAsync(
        ResearchPlan plan,
        AnalysisResult analysis,
        CancellationToken cancellationToken = default);
}
