using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using myFirstDotnetProject.Agents.Models;
using myFirstDotnetProject.Data;
using myFirstDotnetProject.Models.Enums;
using myFirstDotnetProject.Services.DataSources.Interfaces;
using myFirstDotnetProject.Services.DataSources.Models;
using myFirstDotnetProject.Services.Interfaces;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class WebApplicationEndToEndTests : IDisposable
{
    private readonly SapHubWebApplicationFactory _factory = new();

    public void Dispose()
    {
        _factory.Dispose();
    }

    [Fact]
    public async Task AnonymousUser_FullResearchLifecycle_ShouldSatisfyAcceptanceCriteria()
    {
        // AC11：無需登入即可直接進入首頁
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var homeResponse = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, homeResponse.StatusCode);
        var homeHtml = await homeResponse.Content.ReadAsStringAsync();
        Assert.Contains("SAP Intelligence Hub", homeHtml);
        var createToken = ExtractAntiForgeryToken(homeHtml);

        // AC01：輸入研究主題並啟動研究
        using var createContent = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Topic"] = "SAP S/4HANA Clean Core 端對端驗收",
            ["__RequestVerificationToken"] = createToken
        });
        var createResponse = await client.PostAsync("/Research/Create", createContent);
        Assert.Equal(HttpStatusCode.Redirect, createResponse.StatusCode);
        var detailLocation = createResponse.Headers.Location?.ToString();
        Assert.NotNull(detailLocation);
        Assert.Contains("/Research/Detail/", detailLocation);

        var sessionId = ExtractSessionIdFromLocation(detailLocation);

        // AC02 / AC04：輪詢進度 API，確認同時提供階段與百分比，直到背景 Worker 完成任務
        JsonElement finalStatus = default;
        var completed = false;
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var statusResponse = await client.GetAsync($"/Research/Status/{sessionId}");
            Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);

            var statusJson = await statusResponse.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(statusJson);
            var root = doc.RootElement.Clone();

            Assert.True(root.TryGetProperty("stageDisplay", out var stageDisplay));
            Assert.False(string.IsNullOrWhiteSpace(stageDisplay.GetString()));
            Assert.True(root.TryGetProperty("progressPercentage", out _));

            if (root.GetProperty("isTerminal").GetBoolean())
            {
                finalStatus = root;
                completed = true;
                break;
            }

            await Task.Delay(100);
        }

        Assert.True(completed, "背景研究任務應在 15 秒內透過 ResearchWorkerService 完成。");
        Assert.Equal("Completed", finalStatus.GetProperty("status").GetString());
        Assert.Equal(100, finalStatus.GetProperty("progressPercentage").GetInt32());

        // AC03 / AC05 / AC06 / AC07 / AC08：檢視研究詳情頁（報告、去重、可信度、資料引用）
        var detailResponse = await client.GetAsync($"/Research/Detail/{sessionId}");
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detailHtml = WebUtility.HtmlDecode(await detailResponse.Content.ReadAsStringAsync());
        Assert.Contains("SAP S/4HANA Clean Core", detailHtml);
        Assert.Contains("資料來源引用", detailHtml);
        Assert.Contains("https://help.sap.com/docs/clean-core-e2e", detailHtml);
        Assert.Contains("重複", detailHtml);

        // AC09：匯出 PDF 報告
        var pdfResponse = await client.GetAsync($"/Research/ExportPdf/{sessionId}");
        Assert.Equal(HttpStatusCode.OK, pdfResponse.StatusCode);
        Assert.Equal("application/pdf", pdfResponse.Content.Headers.ContentType?.MediaType);
        var pdfBytes = await pdfResponse.Content.ReadAsByteArrayAsync();
        Assert.True(pdfBytes.Length > 1024);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));

        // AC10：檢視歷史紀錄與關鍵字/狀態篩選
        var historyResponse = await client.GetAsync("/Research/History?q=Clean+Core&status=Completed");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var historyHtml = await historyResponse.Content.ReadAsStringAsync();
        Assert.Contains("SAP S/4HANA Clean Core 端對端驗收", WebUtility.HtmlDecode(historyHtml));

        // 驗證單筆刪除流程
        var deleteToken = ExtractAntiForgeryToken(historyHtml);
        using var deleteContent = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = deleteToken
        });
        var deleteResponse = await client.PostAsync($"/Research/Delete/{sessionId}", deleteContent);
        Assert.Equal(HttpStatusCode.Redirect, deleteResponse.StatusCode);

        var afterDeleteStatus = await client.GetAsync($"/Research/Status/{sessionId}");
        Assert.Equal(HttpStatusCode.NotFound, afterDeleteStatus.StatusCode);
    }

    [Fact]
    public async Task ClientIdentity_AcrossRequestsAndClients_ShouldPersistAndIsolate()
    {
        var ownerClientId = "e2eownerclientid1234567890abcdef1234567890abcdef1234567890abcdef";
        var otherClientId = "e2eotherclientid1234567890abcdef1234567890abcdef1234567890abcdef";

        int sessionId;
        using (var ownerClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        }))
        {
            ownerClient.DefaultRequestHeaders.Add("X-Client-Id", ownerClientId);
            var homeHtml = await ownerClient.GetStringAsync("/");
            var token = ExtractAntiForgeryToken(homeHtml);

            using var createContent = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Topic"] = "SAP BTP 匿名識別隔離驗收",
                ["__RequestVerificationToken"] = token
            });
            var createResponse = await ownerClient.PostAsync("/Research/Create", createContent);
            Assert.Equal(HttpStatusCode.Redirect, createResponse.StatusCode);
            sessionId = ExtractSessionIdFromLocation(createResponse.Headers.Location!.ToString());
        }

        // AC12：模擬重新開啟瀏覽器，以新的 HttpClient 帶入原識別碼仍可取得紀錄
        using (var reopenedClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false
        }))
        {
            reopenedClient.DefaultRequestHeaders.Add("X-Client-Id", ownerClientId);

            var statusResponse = await reopenedClient.GetAsync($"/Research/Status/{sessionId}");
            Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);

            var historyHtml = await reopenedClient.GetStringAsync("/Research/History");
            Assert.Contains("SAP BTP 匿名識別隔離驗收", WebUtility.HtmlDecode(historyHtml));
        }

        // NFR07 / FR26：不同匿名識別碼不得存取他人的研究紀錄
        using (var otherClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false
        }))
        {
            otherClient.DefaultRequestHeaders.Add("X-Client-Id", otherClientId);

            var otherStatus = await otherClient.GetAsync($"/Research/Status/{sessionId}");
            Assert.Equal(HttpStatusCode.NotFound, otherStatus.StatusCode);

            var otherBatchStatus = await otherClient.GetStringAsync($"/Research/Statuses?ids={sessionId}");
            Assert.Equal("[]", otherBatchStatus.Trim());

            var otherDetail = await otherClient.GetAsync($"/Research/Detail/{sessionId}");
            Assert.Equal(HttpStatusCode.Redirect, otherDetail.StatusCode);
            Assert.Contains("/Research/History", otherDetail.Headers.Location?.ToString());

            var otherPdf = await otherClient.GetAsync($"/Research/ExportPdf/{sessionId}");
            Assert.Equal(HttpStatusCode.Redirect, otherPdf.StatusCode);
        }
    }

    [Fact]
    public async Task HealthEndpoint_ShouldReturnStructuredJsonWithPostgresAndLlmChecks()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.Equal("Healthy", root.GetProperty("status").GetString());
        var checkNames = root.GetProperty("checks")
            .EnumerateArray()
            .Select(c => c.GetProperty("name").GetString())
            .ToHashSet();

        Assert.Contains("postgresql", checkNames);
        Assert.Contains("llm", checkNames);
    }

    [Fact]
    public async Task Create_WithInvalidTopic_ShouldRejectAndRedirectHome()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var homeHtml = await client.GetStringAsync("/");
        var token = ExtractAntiForgeryToken(homeHtml);

        using var invalidContent = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Topic"] = "A", // 短於 MinLength(2)
            ["__RequestVerificationToken"] = token
        });

        var response = await client.PostAsync("/Research/Create", invalidContent);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.ToString());
    }

    private static string ExtractAntiForgeryToken(string html)
    {
        var match = Regex.Match(
            html,
            @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""",
            RegexOptions.IgnoreCase);
        Assert.True(match.Success, "頁面中應包含 Anti-Forgery Token 隱藏欄位。");
        return match.Groups[1].Value;
    }

    private static int ExtractSessionIdFromLocation(string location)
    {
        var match = Regex.Match(location, @"/Research/Detail/(\d+)", RegexOptions.IgnoreCase);
        Assert.True(match.Success, $"無法從導向路徑解析 SessionId：{location}");
        return int.Parse(match.Groups[1].Value);
    }

    private sealed class SapHubWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _dbName = $"SapHubE2E_{Guid.NewGuid():N}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=localhost;Database=e2e_inmemory;Username=test;Password=test");

            builder.ConfigureTestServices(services =>
            {
                // 移除 Npgsql 的 DbContext 註冊，改用測試專屬 InMemory 資料庫
                var dbDescriptors = services
                    .Where(d =>
                        d.ServiceType == typeof(DbContextOptions<AppDbContext>) ||
                        d.ServiceType == typeof(DbContextOptions) ||
                        (d.ServiceType.IsGenericType &&
                         d.ServiceType.GenericTypeArguments.Length == 1 &&
                         d.ServiceType.GenericTypeArguments[0] == typeof(AppDbContext) &&
                         d.ServiceType.Name.Contains("DbContextOptionsConfiguration", StringComparison.Ordinal)))
                    .ToList();

                foreach (var descriptor in dbDescriptors)
                {
                    services.Remove(descriptor);
                }

                services.AddDbContext<AppDbContext>(options =>
                    options.UseInMemoryDatabase(_dbName));

                // 替換外部 LLM 與外部資料來源蒐集器為穩定離線假實作
                services.RemoveAll<ILlmClientService>();
                services.AddSingleton<ILlmClientService, E2EFakeLlmClient>();

                services.RemoveAll<ISourceCollector>();
                services.AddScoped<ISourceCollector>(_ => new E2EFakeCollector());
            });
        }
    }

    private sealed class E2EFakeCollector : ISourceCollector
    {
        public string Name => "E2E SAP Test Collector";
        public DataSourceType PrimarySourceType => DataSourceType.SapOfficialDocs;
        public bool IsEnabled => true;

        public Task<SourceCollectionBatch> CollectAsync(
            SourceSearchRequest request,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<CollectedSourceDraft> items =
            [
                new(
                    DataSourceType.SapOfficialDocs,
                    "SAP S/4HANA Clean Core Architecture Official Guide",
                    "https://help.sap.com/docs/clean-core-e2e",
                    DateTimeOffset.UtcNow.AddDays(-5),
                    SourceFetchStatus.Succeeded,
                    "官方 Clean Core 架構指南，詳述 ABAP Cloud 與 SAP BTP Side-by-Side 擴充設計。"),
                new(
                    DataSourceType.TechNews,
                    "SAP S/4HANA Clean Core Architecture Official Guide - News",
                    "https://news.example.com/clean-core-e2e-copy",
                    DateTimeOffset.UtcNow.AddDays(-4),
                    SourceFetchStatus.Succeeded,
                    "新聞轉載整理官方 Clean Core 架構指南與 ABAP Cloud 擴充設計。"),
                new(
                    DataSourceType.SapCommunity,
                    "SAP Community Clean Core Implementation Lessons",
                    "https://community.sap.com/t5/clean-core/e2e-lessons/ba-p/98765",
                    DateTimeOffset.UtcNow.AddDays(-14),
                    SourceFetchStatus.Succeeded,
                    "SAP Community 分享實務上線經驗與技術評估方式。"),
                new(
                    DataSourceType.TechForum,
                    "Forum comment about legacy SAP tweaks",
                    "https://forum.example.org/sap-legacy-note",
                    DateTimeOffset.UtcNow.AddYears(-3),
                    SourceFetchStatus.Succeeded,
                    "簡短論壇留言。")
            ];

            return Task.FromResult(new SourceCollectionBatch(Name, PrimarySourceType, true, items));
        }
    }

    private sealed class E2EFakeLlmClient : ILlmClientService
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public bool IsConfigured => true;
        public string ProviderName => "E2E-Fake";
        public string ModelName => "e2e-test-model";

        public Task<string> CompleteAsync(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult("""
                # SAP S/4HANA Clean Core 端對端驗收報告

                ## 執行摘要
                本報告驗證 SAP S/4HANA Clean Core 的核心設計與導入實務 [1][2]。

                ## 近期發展動態
                SAP 官方與社群持續強化 ABAP Cloud 擴充治理工具 [1][2]。

                ## 技術分析與比較
                | 面向 | In-App 擴充 | Side-by-Side (BTP) |
                | :--- | :--- | :--- |
                | 升級成本 | 低 | 極低 |
                | 適用範圍 | 核心微調 [1] | 跨系統與 AI 應用 [2] |

                ## 發展趨勢與建議
                企業應循序漸進落實 Clean Core 治理機制 [1][2]。
                """);
        }

        public Task<T> CompleteJsonAsync<T>(
            string systemPrompt,
            string userPrompt,
            LlmRequestOptions? requestOptions = null,
            CancellationToken cancellationToken = default)
        {
            string json;
            if (systemPrompt.Contains("Orchestrator Planner", StringComparison.Ordinal))
            {
                json = """
                    {
                      "normalizedTopic": "SAP S/4HANA Clean Core",
                      "researchObjective": "驗證端對端 Multi-Agent 研究管線",
                      "subQuestions": ["Clean Core 核心原則為何？"],
                      "searchKeywords": ["SAP Clean Core", "ABAP Cloud"],
                      "recommendedSections": ["執行摘要", "近期發展動態", "技術分析與比較", "發展趨勢與建議", "資料來源引用"]
                    }
                    """;
            }
            else if (systemPrompt.Contains("階段 A", StringComparison.Ordinal))
            {
                json = """
                    {
                      "sourceAssessments": [
                        { "sourceIndex": 0, "credibility": "High", "isDuplicate": false, "duplicateOfIndex": null, "summary": "SAP 官方 Clean Core 架構指南摘要。" },
                        { "sourceIndex": 1, "credibility": "Medium", "isDuplicate": true, "duplicateOfIndex": 0, "summary": "重複轉載之新聞摘要。" },
                        { "sourceIndex": 2, "credibility": "Medium", "isDuplicate": false, "duplicateOfIndex": null, "summary": "SAP Community 導入經驗摘要。" },
                        { "sourceIndex": 3, "credibility": "Low", "isDuplicate": false, "duplicateOfIndex": null, "summary": "匿名論壇簡短討論。" }
                      ]
                    }
                    """;
            }
            else
            {
                json = """
                    {
                      "executiveSummary": "Clean Core 為 S/4HANA 永續升級之關鍵架構策略 [1]。",
                      "recentDevelopments": "ABAP Cloud 與 BTP 整合方案持續完善 [1][2]。",
                      "keyFindings": ["官方文件建議零核心修改 [1]", "社群實務強調治理流程 [2]"],
                      "technicalAnalysis": "透過標準釋放 API 與 BTP 達成解耦 [1]。",
                      "technicalComparison": "比較 In-App 與 Side-by-Side 擴充模型 [1][2]。",
                      "trendAnalysis": "未來將結合生成式 AI 與自動化檢測工具 [1]。"
                    }
                    """;
            }

            return Task.FromResult(JsonSerializer.Deserialize<T>(json, JsonOptions)!);
        }
    }
}
