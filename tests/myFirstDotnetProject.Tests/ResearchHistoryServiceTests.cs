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
    public async Task CreateSessionAsync_ShouldTrimTopicAndSetInitialPendingState()
    {
        await using var context = CreateInMemoryContext();
        var service = new ResearchHistoryService(context, NullLogger<ResearchHistoryService>.Instance);

        var session = await service.CreateSessionAsync("  SAP S/4HANA Clean Core  ");

        Assert.True(session.Id > 0);
        Assert.Equal("SAP S/4HANA Clean Core", session.Topic);
        Assert.Equal(ResearchStatus.Pending, session.Status);
        Assert.Equal(ResearchStage.NotStarted, session.CurrentStage);
        Assert.Equal(0, session.ProgressPercentage);
        Assert.Null(session.CompletedAt);
    }

    [Fact]
    public async Task GetHistoryAsync_ShouldOrderByCreatedAtDescendingAndRespectTakeLimit()
    {
        await using var context = CreateInMemoryContext();
        var now = DateTimeOffset.UtcNow;

        context.ResearchSessions.AddRange(
            new ResearchSession { Topic = "Older Topic", CreatedAt = now.AddMinutes(-10) },
            new ResearchSession { Topic = "Middle Topic", CreatedAt = now.AddMinutes(-5) },
            new ResearchSession { Topic = "Newest Topic", CreatedAt = now }
        );
        await context.SaveChangesAsync();

        var service = new ResearchHistoryService(context, NullLogger<ResearchHistoryService>.Instance);

        var all = await service.GetHistoryAsync();
        Assert.Equal(3, all.Count);
        Assert.Equal("Newest Topic", all[0].Topic);
        Assert.Equal("Middle Topic", all[1].Topic);
        Assert.Equal("Older Topic", all[2].Topic);

        var topTwo = await service.GetHistoryAsync(take: 2);
        Assert.Equal(2, topTwo.Count);
        Assert.Equal("Newest Topic", topTwo[0].Topic);
    }

    [Fact]
    public async Task GetSessionDetailAsync_ShouldReturnSourcesOrderedByDuplicateAndCredibility()
    {
        await using var context = CreateInMemoryContext();
        var session = new ResearchSession
        {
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
        var detail = await service.GetSessionDetailAsync(session.Id);

        Assert.NotNull(detail);
        Assert.Equal("# 報告內容", detail.ReportMarkdown);
        Assert.Equal(3, detail.Sources.Count);
        Assert.Equal("Official Doc", detail.Sources[0].Title);
        Assert.Equal("News Article", detail.Sources[1].Title);
        Assert.Equal("Duplicate Source", detail.Sources[2].Title);
    }

    [Fact]
    public async Task DeleteSessionAsync_ShouldRemoveSessionAndReturnFalseWhenMissing()
    {
        await using var context = CreateInMemoryContext();
        var service = new ResearchHistoryService(context, NullLogger<ResearchHistoryService>.Instance);
        var created = await service.CreateSessionAsync("SAP CAP Model");

        var deleted = await service.DeleteSessionAsync(created.Id);
        var deletedAgain = await service.DeleteSessionAsync(created.Id);

        Assert.True(deleted);
        Assert.False(deletedAgain);
        Assert.Empty(context.ResearchSessions);
    }

    [Fact]
    public async Task ClearAllHistoryAsync_ShouldRemoveAllSessionsAndReturnDeletedCount()
    {
        await using var context = CreateInMemoryContext();
        var service = new ResearchHistoryService(context, NullLogger<ResearchHistoryService>.Instance);
        await service.CreateSessionAsync("Topic 1");
        await service.CreateSessionAsync("Topic 2");

        var count = await service.ClearAllHistoryAsync();
        var secondClear = await service.ClearAllHistoryAsync();

        Assert.Equal(2, count);
        Assert.Equal(0, secondClear);
        Assert.Empty(context.ResearchSessions);
    }
}
