using myFirstDotnetProject.Models.Entities;
using myFirstDotnetProject.ViewModels;

namespace myFirstDotnetProject.Services.Interfaces;

public interface IResearchHistoryService
{
    Task<bool> CanConnectAsync(CancellationToken cancellationToken = default);

    Task<ResearchSession> CreateSessionAsync(string topic, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ResearchHistoryItemViewModel>> GetHistoryAsync(int? take = null, CancellationToken cancellationToken = default);

    Task<ResearchDetailViewModel?> GetSessionDetailAsync(int id, CancellationToken cancellationToken = default);

    Task<bool> DeleteSessionAsync(int id, CancellationToken cancellationToken = default);

    Task<int> ClearAllHistoryAsync(CancellationToken cancellationToken = default);
}
