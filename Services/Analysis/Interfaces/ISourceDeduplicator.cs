using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Services.Analysis.Models;

namespace myFirstDotnetProject.Services.Analysis.Interfaces;

public interface ISourceDeduplicator
{
    IReadOnlyList<DeduplicationDecision> Deduplicate(
        IReadOnlyList<CollectedSourceDraft> sources,
        IReadOnlyList<CredibilityAssessment> credibilityAssessments);
}
