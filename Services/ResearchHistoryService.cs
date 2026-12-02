using Microsoft.EntityFrameworkCore;
using myFirstDotnetProject.Data;
using myFirstDotnetProject.Models.Entities;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Services.Interfaces;
using myFirstDotnetProject.ViewModels;

namespace myFirstDotnetProject.Services;

public class ResearchHistoryService : IResearchHistoryService
{
    private const int MaxBatchStatusQueryCount = 50;

    private readonly AppDbContext _dbContext;
    private readonly ILogger<ResearchHistoryService> _logger;

    public ResearchHistoryService(AppDbContext dbContext, ILogger<ResearchHistoryService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public Task<bool> CanConnectAsync(CancellationToken cancellationToken = default)
    {
        return _dbContext.Database.CanConnectAsync(cancellationToken);
    }

    public async Task<ResearchSession> CreateSessionAsync(
        string topic,
        string clientId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);

        var normalizedTopic = topic.Trim();
        var normalizedClientId = clientId.Trim();

        var session = new ResearchSession
        {
            ClientId = normalizedClientId,
            Topic = normalizedTopic,
            Status = ResearchStatus.Pending,
            CurrentStage = ResearchStage.NotStarted,
            ProgressPercentage = 0,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _dbContext.ResearchSessions.Add(session);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("已建立新的研究紀錄 #{SessionId}，主題：{Topic}", session.Id, session.Topic);
        return session;
    }

    public async Task<IReadOnlyList<ResearchHistoryItemViewModel>> GetHistoryAsync(
        string clientId,
        int? take = null,
        string? searchKeyword = null,
        ResearchStatus? statusFilter = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return [];
        }

        var normalizedClientId = clientId.Trim();

        IQueryable<ResearchSession> query = _dbContext.ResearchSessions
            .AsNoTracking()
            .Where(s => s.ClientId == normalizedClientId);

        if (statusFilter.HasValue)
        {
            var status = statusFilter.Value;
            query = query.Where(s => s.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(searchKeyword))
        {
            var loweredKeyword = searchKeyword.Trim().ToLower();
            query = query.Where(s => s.Topic.ToLower().Contains(loweredKeyword));
        }

        query = query
            .OrderByDescending(s => s.CreatedAt)
            .ThenByDescending(s => s.Id);

        if (take is > 0)
        {
            query = query.Take(take.Value);
        }

        return await query
            .Select(s => new ResearchHistoryItemViewModel
            {
                Id = s.Id,
                Topic = s.Topic,
                Status = s.Status,
                CurrentStage = s.CurrentStage,
                ProgressPercentage = s.ProgressPercentage,
                SourceCount = s.Sources.Count,
                HasReport = !string.IsNullOrWhiteSpace(s.ReportMarkdown),
                CreatedAt = s.CreatedAt,
                CompletedAt = s.CompletedAt
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<int> GetHistoryCountAsync(
        string clientId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return 0;
        }

        var normalizedClientId = clientId.Trim();
        return await _dbContext.ResearchSessions
            .AsNoTracking()
            .CountAsync(s => s.ClientId == normalizedClientId, cancellationToken);
    }

    public async Task<ResearchDetailViewModel?> GetSessionDetailAsync(
        int id,
        string clientId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return null;
        }

        var normalizedClientId = clientId.Trim();

        return await _dbContext.ResearchSessions
            .AsNoTracking()
            .Where(s => s.Id == id && s.ClientId == normalizedClientId)
            .Select(s => new ResearchDetailViewModel
            {
                Id = s.Id,
                Topic = s.Topic,
                Status = s.Status,
                CurrentStage = s.CurrentStage,
                ProgressPercentage = s.ProgressPercentage,
                ReportMarkdown = s.ReportMarkdown,
                ErrorMessage = s.ErrorMessage,
                CreatedAt = s.CreatedAt,
                CompletedAt = s.CompletedAt,
                Sources = s.Sources
                    .OrderBy(src => src.IsDuplicate)
                    .ThenByDescending(src => src.Credibility)
                    .ThenBy(src => src.Id)
                    .Select(src => new ResearchSourceViewModel
                    {
                        Id = src.Id,
                        SourceType = src.SourceType,
                        Title = src.Title,
                        Url = src.Url,
                        PublishedAt = src.PublishedAt,
                        FetchStatus = src.FetchStatus,
                        Credibility = src.Credibility,
                        IsDuplicate = src.IsDuplicate,
                        Summary = src.Summary
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ResearchStatusViewModel>> GetSessionStatusesAsync(
        IReadOnlyCollection<int> ids,
        string clientId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(clientId) || ids.Count == 0)
        {
            return [];
        }

        var normalizedClientId = clientId.Trim();
        var distinctIds = ids
            .Where(id => id > 0)
            .Distinct()
            .Take(MaxBatchStatusQueryCount)
            .ToArray();

        if (distinctIds.Length == 0)
        {
            return [];
        }

        var rows = await _dbContext.ResearchSessions
            .AsNoTracking()
            .Where(s => s.ClientId == normalizedClientId && distinctIds.Contains(s.Id))
            .Select(s => new
            {
                s.Id,
                s.Status,
                s.CurrentStage,
                s.ProgressPercentage,
                SourceCount = s.Sources.Count,
                ActiveSourceCount = s.Sources.Count(src => !src.IsDuplicate),
                HasReport = !string.IsNullOrWhiteSpace(s.ReportMarkdown),
                s.ErrorMessage,
                s.CompletedAt
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new ResearchStatusViewModel
            {
                Id = r.Id,
                Status = r.Status.ToString(),
                StatusDisplay = r.Status.ToDisplayName(),
                StatusBadgeClass = r.Status.ToBadgeClass(),
                CurrentStage = r.CurrentStage.ToString(),
                StageNumber = (int)r.CurrentStage,
                StageDisplay = r.CurrentStage.ToDisplayName(),
                ProgressPercentage = r.ProgressPercentage,
                SourceCount = r.SourceCount,
                ActiveSourceCount = r.ActiveSourceCount,
                HasReport = r.HasReport,
                ErrorMessage = r.ErrorMessage,
                CompletedAtDisplay = r.CompletedAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                IsTerminal = r.Status is ResearchStatus.Completed
                    or ResearchStatus.PartiallyCompleted
                    or ResearchStatus.Failed
            })
            .ToList();
    }

    public async Task<bool> DeleteSessionAsync(
        int id,
        string clientId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return false;
        }

        var normalizedClientId = clientId.Trim();
        var session = await _dbContext.ResearchSessions
            .FirstOrDefaultAsync(s => s.Id == id && s.ClientId == normalizedClientId, cancellationToken);

        if (session is null)
        {
            return false;
        }

        _dbContext.ResearchSessions.Remove(session);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("已刪除研究紀錄 #{SessionId}", id);
        return true;
    }

    public async Task<int> ClearAllHistoryAsync(
        string clientId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return 0;
        }

        var normalizedClientId = clientId.Trim();
        var sessions = await _dbContext.ResearchSessions
            .Where(s => s.ClientId == normalizedClientId)
            .ToListAsync(cancellationToken);

        if (sessions.Count == 0)
        {
            return 0;
        }

        _dbContext.ResearchSessions.RemoveRange(sessions);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("已清除目前瀏覽器的 {Count} 筆歷史研究紀錄", sessions.Count);
        return sessions.Count;
    }

    public async Task<int> RecoverInterruptedSessionsAsync(CancellationToken cancellationToken = default)
    {
        var interruptedSessions = await _dbContext.ResearchSessions
            .Where(s => s.Status == ResearchStatus.Pending || s.Status == ResearchStatus.Running)
            .ToListAsync(cancellationToken);

        if (interruptedSessions.Count == 0)
        {
            return 0;
        }

        var recoveredAt = DateTimeOffset.UtcNow;
        foreach (var session in interruptedSessions)
        {
            session.Status = ResearchStatus.Failed;
            session.CompletedAt = recoveredAt;
            session.ErrorMessage = "研究任務因系統重新啟動而中斷，請點擊「重新研究此主題」再次執行。";
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogWarning("系統啟動復原：已將 {Count} 筆中斷的研究任務標記為失敗。", interruptedSessions.Count);
        return interruptedSessions.Count;
    }
}
