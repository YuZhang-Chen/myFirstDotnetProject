using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using myFirstDotnetProject.Data;
using myFirstDotnetProject.Models.Entities;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Services;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class ResearchHistoryServiceTests
{
    private const string ClientA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string ClientB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    [Fact]
    public async Task CanConnectAsync_ShouldReturnTrueForInMemoryDatabase()
    {
        await using var context = CreateInMemoryContext();
        var service = new ResearchHistoryService(context, NullLogger<ResearchHistoryService>.Instance);

        var canConnect = await service.CanConnectAsync();

        Assert.True(canConnect);
    }

    [Fact]
    public async Task CreateSessionAsync_ShouldTrimTopicBindClientIdAndSetInitialPendingState()
    {
        await using var context = CreateInMemoryContext();
        var service = new ResearchHistoryService(context, NullLogger<ResearchHistoryService>.Instance);

        var session = await service.CreateSessionAsync("  SAP S/4HANA Clean Core  ", ClientA);

        Assert.True(session.Id > 0);
        Assert.Equal(ClientA, session.ClientId);
        Assert.Equal("SAP S/4HANA Clean Core", session.Topic);
        Assert.Equal(ResearchStatus.Pending, session.Status);
        Assert.Equal(ResearchStage.NotStarted, session.CurrentStage);
        Assert.Equal(0, session.ProgressPercentage);
        Assert.Null(session.CompletedAt);
    }

    [Fact]
    public async Task GetHistoryAsync_ShouldIsolateByClientIdOrderDescendingAndRespectFilters()
    {
        await using var context = CreateInMemoryContext();
        var now = DateTimeOffset.UtcNow;

        context.ResearchSessions.AddRange(
            new ResearchSession { ClientId = ClientA, Topic = "Older SAP BTP Topic", Status = ResearchStatus.Completed, CreatedAt = now.AddMinutes(-10) },
            new ResearchSession { ClientId = ClientA, Topic = "Middle SAP Joule Topic", Status = ResearchStatus.Running, CreatedAt = now.AddMinutes(-5) },
            new ResearchSession { ClientId = ClientA, Topic = "Newest SAP BTP Clean Core", Status = ResearchStatus.Completed, CreatedAt = now },
            new ResearchSession { ClientId = ClientB, Topic = "Other Client SAP BTP Secret", Status = ResearchStatus.Completed, CreatedAt = now.AddMinutes(1) }
        );
        await context.SaveChangesAsync();

        var service = new ResearchHistoryService(context, NullLogger<ResearchHistoryService>.Instance);

        var allClientA = await service.GetHistoryAsync(ClientA);
        Assert.Equal(3, allClientA.Count);
        Assert.Equal("Newest SAP BTP Clean Core", allClientA[0].Topic);
        Assert.Equal("Middle SAP Joule Topic", allClientA[1].Topic);
        Assert.Equal("Older SAP BTP Topic", allClientA[2].Topic);

        var topTwo = await service.GetHistoryAsync(ClientA, take: 2);
        Assert.Equal(2, topTwo.Count);

        var filtered = await service.GetHistoryAsync(ClientA, searchKeyword: "btp", statusFilter: ResearchStatus.Completed);
        Assert.Equal(2, filtered.Count);
        Assert.All(filtered, item => Assert.Contains("BTP", item.Topic));

        var clientBHistory = await service.GetHistoryAsync(ClientB);
        Assert.Single(clientBHistory);
        Assert.Equal("Other Client SAP BTP Secret", clientBHistory[0].Topic);
    }

    [Fact]
    public async Task GetSessionDetailAsync_ShouldIsolateByClientIdAndOrderSources()
    {
        await using var context = CreateInMemoryContext();
        var session = new ResearchSession
        {
            ClientId = ClientA,
            Topic = "SAP BTP Joule",
            Status = ResearchStatus.Completed,
            CurrentStage = ResearchStage.Completed,
            ProgressPercentage = 100,
            ReportMarkdown = "# 報告內容",
            Sources =
            [
                new ResearchSource
                {
                    SourceType = DataSourceType.TechForum,
                    Title = "Duplicate Source",
                    Url = "https://example.com/dup",
                    Credibility = CredibilityLevel.High,
                    IsDuplicate = true
                },
                new ResearchSource
                {
                    SourceType = DataSourceType.SapOfficialDocs,
                    Title = "Official Doc",
                    Url = "https://help.sap.com/joule",
                    Credibility = CredibilityLevel.High,
                    IsDuplicate = false
                },
                new ResearchSource
                {
                    SourceType = DataSourceType.TechNews,
                    Title = "News Article",
                    Url = "https://news.example.com/sap",
                    Credibility = CredibilityLevel.Medium,
                    IsDuplicate = false
                }
            ]
        };
        context.ResearchSessions.Add(session);
        await context.SaveChangesAsync();

        var service = new ResearchHistoryService(context, NullLogger<ResearchHistoryService>.Instance);

        // 其他瀏覽器無法讀取
        var unauthorizedDetail = await service.GetSessionDetailAsync(session.Id, ClientB);
        Assert.Null(unauthorizedDetail);

        // 本人可正常讀取且來源排序正確
        var detail = await service.GetSessionDetailAsync(session.Id, ClientA);
        Assert.NotNull(detail);
        Assert.Equal("# 報告內容", detail.ReportMarkdown);
        Assert.Equal(3, detail.Sources.Count);
        Assert.Equal("Official Doc", detail.Sources[0].Title);
        Assert.Equal("News Article", detail.Sources[1].Title);
        Assert.Equal("Duplicate Source", detail.Sources[2].Title);
    }

    [Fact]
    public async Task GetSessionStatusesAsync_ShouldReturnOnlyOwnedSessionsWithStageNumbers()
    {
        await using var context = CreateInMemoryContext();
        var s1 = new ResearchSession
        {
            ClientId = ClientA,
            Topic = "Topic A1",
            Status = ResearchStatus.Running,
            CurrentStage = ResearchStage.AnalyzingData,
            ProgressPercentage = 60
        };
        var s2 = new ResearchSession
        {
            ClientId = ClientB,
            Topic = "Topic B1",
            Status = ResearchStatus.Completed,
            CurrentStage = ResearchStage.Completed,
            ProgressPercentage = 100,
            ReportMarkdown = "# Done"
        };
        context.ResearchSessions.AddRange(s1, s2);
        await context.SaveChangesAsync();

        var service = new ResearchHistoryService(context, NullLogger<ResearchHistoryService>.Instance);
        var statuses = await service.GetSessionStatusesAsync([s1.Id, s2.Id], ClientA);

        var only = Assert.Single(statuses);
        Assert.Equal(s1.Id, only.Id);
        Assert.Equal((int)ResearchStage.AnalyzingData, only.StageNumber);
        Assert.Equal(60, only.ProgressPercentage);
        Assert.False(only.IsTerminal);
    }

    [Fact]
    public async Task DeleteAndClearAll_ShouldOnlyAffectOwnedClientSessions()
    {
        await using var context = CreateInMemoryContext();
        var service = new ResearchHistoryService(context, NullLogger<ResearchHistoryService>.Instance);
        var a1 = await service.CreateSessionAsync("Client A Topic 1", ClientA);
        var a2 = await service.CreateSessionAsync("Client A Topic 2", ClientA);
        var b1 = await service.CreateSessionAsync("Client B Topic 1", ClientB);

        // Client B 不能刪除 Client A 的紀錄
        Assert.False(await service.DeleteSessionAsync(a1.Id, ClientB));

        // Client A 可刪除自己的紀錄
        Assert.True(await service.DeleteSessionAsync(a1.Id, ClientA));
        Assert.False(await service.DeleteSessionAsync(a1.Id, ClientA));

        // Client A 清除全部時不應影響 Client B
        var clearedCount = await service.ClearAllHistoryAsync(ClientA);
        Assert.Equal(1, clearedCount);
        Assert.Equal(0, await service.GetHistoryCountAsync(ClientA));
        Assert.Equal(1, await service.GetHistoryCountAsync(ClientB));
        Assert.NotNull(await service.GetSessionDetailAsync(b1.Id, ClientB));
        Assert.Null(await service.GetSessionDetailAsync(a2.Id, ClientA));
    }

    [Fact]
    public async Task RecoverInterruptedSessionsAsync_ShouldMarkPendingAndRunningAsFailedOnly()
    {
        await using var context = CreateInMemoryContext();
        context.ResearchSessions.AddRange(
            new ResearchSession { ClientId = ClientA, Topic = "Pending Task", Status = ResearchStatus.Pending, CurrentStage = ResearchStage.NotStarted, ProgressPercentage = 0 },
            new ResearchSession { ClientId = ClientA, Topic = "Running Task", Status = ResearchStatus.Running, CurrentStage = ResearchStage.CollectingData, ProgressPercentage = 35 },
            new ResearchSession { ClientId = ClientA, Topic = "Completed Task", Status = ResearchStatus.Completed, CurrentStage = ResearchStage.Completed, ProgressPercentage = 100 }
        );
        await context.SaveChangesAsync();

        var service = new ResearchHistoryService(context, NullLogger<ResearchHistoryService>.Instance);
        var recoveredCount = await service.RecoverInterruptedSessionsAsync();

        Assert.Equal(2, recoveredCount);

        var all = await context.ResearchSessions.AsNoTracking().ToListAsync();
        Assert.Equal(2, all.Count(s => s.Status == ResearchStatus.Failed && s.CompletedAt.HasValue && !string.IsNullOrWhiteSpace(s.ErrorMessage)));
        Assert.Single(all, s => s.Status == ResearchStatus.Completed);
    }
}
