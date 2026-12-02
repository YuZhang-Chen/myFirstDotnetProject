using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Services.Analysis.Models;

namespace myFirstDotnetProject.Services.Analysis.Interfaces;

public interface ICredibilityEvaluator
{
    CredibilityAssessment Evaluate(CollectedSourceDraft source, DateTimeOffset? utcNow = null);

    CredibilityLevel Calibrate(CredibilityAssessment baseline, CredibilityLevel? llmSuggested);
}
