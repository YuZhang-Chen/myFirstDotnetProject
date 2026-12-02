using myFirstDotnetProject.Models.Entities;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.ViewModels;

namespace myFirstDotnetProject.Services.Interfaces;

public interface IResearchHistoryService
{
    Task<bool> CanConnectAsync(CancellationToken cancellationToken = default);

    Task<ResearchSession> CreateSessionAsync(
        string topic,
        string clientId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ResearchHistoryItemViewModel>> GetHistoryAsync(
        string clientId,
        int? take = null,
        string? searchKeyword = null,
        ResearchStatus? statusFilter = null,
        CancellationToken cancellationToken = default);

    Task<int> GetHistoryCountAsync(
        string clientId,
        CancellationToken cancellationToken = default);

    Task<ResearchDetailViewModel?> GetSessionDetailAsync(
        int id,
        string clientId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ResearchStatusViewModel>> GetSessionStatusesAsync(
        IReadOnlyCollection<int> ids,
        string clientId,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteSessionAsync(
        int id,
        string clientId,
        CancellationToken cancellationToken = default);

    Task<int> ClearAllHistoryAsync(
        string clientId,
        CancellationToken cancellationToken = default);

    Task<int> RecoverInterruptedSessionsAsync(CancellationToken cancellationToken = default);
}
