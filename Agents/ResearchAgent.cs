using Microsoft.Extensions.Options;
using myFirstDotnetProject.Agents.Interfaces;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.DataSources;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;

namespace myFirstDotnetProject.Agents;

public class ResearchAgent : IResearchAgent
{
    private readonly IReadOnlyList<ISourceCollector> _collectors;
    private readonly ResearchDataSourcesOptions _options;
    private readonly ILogger<ResearchAgent> _logger;

    public ResearchAgent(
        IEnumerable<ISourceCollector> collectors,
        IOptions<ResearchDataSourcesOptions> options,
        ILogger<ResearchAgent> logger)
    {
        _collectors = collectors.ToList();
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ResearchCollectionResult> CollectAsync(
        ResearchPlan plan,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var enabledCollectors = _collectors.Where(c => c.IsEnabled).ToList();
        if (enabledCollectors.Count == 0)
        {
            _logger.LogWarning("目前未啟用任何資料來源蒐集器，無法蒐集主題「{Topic}」之資料。", plan.NormalizedTopic);
            return new ResearchCollectionResult(
                Sources: [],
                FailedSourceNotes: ["目前未啟用任何資料來源蒐集器。"],
                HasPartialFailures: true);
        }

        var keywords = plan.SearchKeywords
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (keywords.Count == 0)
        {
            keywords.Add(plan.NormalizedTopic);
        }

        DateTimeOffset? cutoff = _options.RecentDaysWindow > 0
            ? DateTimeOffset.UtcNow.AddDays(-_options.RecentDaysWindow)
            : null;

        var request = new SourceSearchRequest(
            Topic: plan.NormalizedTopic,
            Keywords: keywords,
            MaxResults: Math.Clamp(_options.MaxResultsPerSource, 1, 10),
            PreferPublishedAfter: cutoff,
            IncludeHistoricalFallback: true);

        _logger.LogInformation(
            "ResearchAgent 開始平行蒐集主題「{Topic}」，啟用 {CollectorCount} 個資料來源蒐集器。",
            plan.NormalizedTopic,
            enabledCollectors.Count);

        var batches = await Task.WhenAll(
            enabledCollectors.Select(c => ExecuteCollectorSafelyAsync(c, request, cancellationToken)));

        var failedNotes = new List<string>();
        var rawItems = new List<CollectedSourceDraft>();

        foreach (var batch in batches)
        {
            if (!batch.IsSuccess || !string.IsNullOrWhiteSpace(batch.ErrorMessage))
            {
                var note = string.IsNullOrWhiteSpace(batch.ErrorMessage)
                    ? $"{batch.CollectorName} 無法取得資料"
                    : batch.ErrorMessage.Trim();
                failedNotes.Add(note);
            }

            rawItems.AddRange(batch.Items);
        }

        var deduplicated = DeduplicateByUrl(rawItems);
        var selectedSources = ApplyRecencyPrioritization(deduplicated, cutoff);

        _logger.LogInformation(
            "ResearchAgent 完成素材蒐集，原始 {RawCount} 筆、去重與篩選後保留 {FinalCount} 筆，失敗註記 {FailedCount} 筆。",
            rawItems.Count,
            selectedSources.Count,
            failedNotes.Count);

        return new ResearchCollectionResult(
            Sources: selectedSources,
            FailedSourceNotes: failedNotes,
            HasPartialFailures: failedNotes.Count > 0);
    }

    private async Task<SourceCollectionBatch> ExecuteCollectorSafelyAsync(
        ISourceCollector collector,
        SourceSearchRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await collector.CollectAsync(request, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "資料來源蒐集器 {CollectorName} 發生未預期例外。", collector.Name);
            return new SourceCollectionBatch(
                collector.Name,
                collector.PrimarySourceType,
                IsSuccess: false,
                Items: [],
                ErrorMessage: $"{collector.Name} 執行失敗（{ex.Message}）");
        }
    }

    private static List<CollectedSourceDraft> DeduplicateByUrl(IEnumerable<CollectedSourceDraft> items)
    {
        var byUrl = new Dictionary<string, CollectedSourceDraft>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Title) ||
                !SourceUrlClassifier.TryValidateHttpUrl(item.Url, out _))
            {
                continue;
            }

            var key = SourceUrlClassifier.NormalizeUrlForDeduplication(item.Url);
            if (!byUrl.TryGetValue(key, out var existing))
            {
                byUrl[key] = item;
                continue;
            }

            // 保留資訊較完整者（優先有發布日期或摘要較長者）
            var existingScore = (existing.PublishedAt.HasValue ? 100 : 0) + existing.RawSnippet.Length;
            var candidateScore = (item.PublishedAt.HasValue ? 100 : 0) + item.RawSnippet.Length;
            if (candidateScore > existingScore)
            {
                byUrl[key] = item;
            }
        }

        return byUrl.Values.ToList();
    }

    private List<CollectedSourceDraft> ApplyRecencyPrioritization(
        IReadOnlyList<CollectedSourceDraft> items,
        DateTimeOffset? cutoff)
    {
        var maxTotal = Math.Clamp(_options.MaxTotalSources, 1, 50);

        if (!cutoff.HasValue)
        {
            return items
                .OrderByDescending(s => s.PublishedAt ?? DateTimeOffset.MinValue)
                .Take(maxTotal)
                .ToList();
        }

        var recent = items
            .Where(s => s.PublishedAt.HasValue && s.PublishedAt.Value >= cutoff.Value)
            .OrderByDescending(s => s.PublishedAt!.Value)
            .ToList();

        var undated = items
            .Where(s => !s.PublishedAt.HasValue)
            .ToList();

        var historical = items
            .Where(s => s.PublishedAt.HasValue && s.PublishedAt.Value < cutoff.Value)
            .OrderByDescending(s => s.PublishedAt!.Value)
            .ToList();

        var ordered = new List<CollectedSourceDraft>(items.Count);
        ordered.AddRange(recent);
        ordered.AddRange(undated);

        // FR09：優先蒐集近期資訊，當近期有效資料不足時補充歷史資料
        if (recent.Count < _options.MinRecentSourcesBeforeHistoricalFallback)
        {
            ordered.AddRange(historical);
        }

        return ordered.Take(maxTotal).ToList();
    }
}
