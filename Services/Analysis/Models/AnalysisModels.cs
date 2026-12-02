using myFirstDotnetProject.Models.Enums;

namespace myFirstDotnetProject.Services.Analysis.Models;

public record CredibilityAssessment(
    CredibilityLevel BaselineLevel,
    CredibilityLevel MinAllowedLevel,
    CredibilityLevel MaxAllowedLevel,
    int Score,
    string Reason);

public record DeduplicationDecision(
    int SourceIndex,
    bool IsDuplicate,
    int? DuplicateOfIndex,
    string? Reason);
