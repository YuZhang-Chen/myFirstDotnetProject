using Microsoft.EntityFrameworkCore;
using myFirstDotnetProject.Data;
using myFirstDotnetProject.Models.Entities;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Services.Interfaces;
using myFirstDotnetProject.ViewModels;

namespace myFirstDotnetProject.Services;

public class ResearchHistoryService : IResearchHistoryService
{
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

    public async Task<ResearchSession> CreateSessionAsync(string topic, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);

        var normalizedTopic = topic.Trim();
        var session = new ResearchSession
        {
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
        int? take = null,
        CancellationToken cancellationToken = default)
    {
        IQueryable<ResearchSession> query = _dbContext.ResearchSessions
            .AsNoTracking()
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

    public async Task<ResearchDetailViewModel?> GetSessionDetailAsync(int id, CancellationToken cancellationToken = default)
    {
        return await _dbContext.ResearchSessions
            .AsNoTracking()
            .Where(s => s.Id == id)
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

    public async Task<bool> DeleteSessionAsync(int id, CancellationToken cancellationToken = default)
    {
        var session = await _dbContext.ResearchSessions
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

        if (session is null)
        {
            return false;
        }

        _dbContext.ResearchSessions.Remove(session);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("已刪除研究紀錄 #{SessionId}", id);
        return true;
    }

    public async Task<int> ClearAllHistoryAsync(CancellationToken cancellationToken = default)
    {
        var sessions = await _dbContext.ResearchSessions.ToListAsync(cancellationToken);
        if (sessions.Count == 0)
        {
            return 0;
        }

        _dbContext.ResearchSessions.RemoveRange(sessions);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("已清除全部 {Count} 筆歷史研究紀錄", sessions.Count);
        return sessions.Count;
    }
}
