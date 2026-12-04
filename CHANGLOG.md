# Change Log

All notable changes to this project will be documented in this file.

The format is based on Keep a Changelog and this project adheres to Semantic Versioning.

## [1.0.1] - 2026-12-04

### Docs - 系統設計文件、使用案例規格與需求追溯矩陣
- 新增 `docs/UML.md` 系統設計說明（使用案例圖、系統架構圖、ER 模型、Agent 類別圖、循序圖、狀態圖、部署圖），以 `docs/images/uml/*.png` 呈現並附 Mermaid 文字版
- 新增 `docs/USE_CASES.md` 使用案例規格（UC01–UC09，含主要／替代／例外流程與業務規則）
- 新增 `docs/TRACEABILITY.md` 需求追溯矩陣（UR→FR→UC、FR01–FR26、NFR01–NFR10、例外處理、AC01–AC12 對應實作與測試）並記錄人工驗收結果

### Test - FR22 進度百分比順序驗證
- 新增 `ResearchOrchestratorTests.ExecuteAsync_WhenAllAgentsSucceed_ShouldReportStageAndProgressInOrder`，驗證各 Agent 執行時的階段與百分比依序為 35、60、85，最終 100 且嚴格遞增
- 測試替身 `StubResearchAgent`／`StubAnalysisAgent`／`StubReportAgent` 新增選用回呼參數，不影響既有測試

## [1.0.0] - 2026-12-04

### Delivery - 容器化打包、CI 品質閘門與 v1.0.0 版本凍結
- 新增 Multi-stage `Dockerfile`（內建 `fonts-noto-cjk` 繁體中文字型支援、非 root 執行與 `/health` 健康檢查）與 `.dockerignore`
- 更新 `Program.cs` 新增選配組態 `Database:ApplyMigrationsOnStartup`（容器啟動時自動套用 EF Core Migration）與 `DisableHttpsRedirection`（容器 HTTP 8080 模式免重導警告），不影響既有本機開發與自動化測試
- 更新 `docker-compose.yml` 納入 `web` 服務支援一鍵全端啟動（PostgreSQL + Web App + pgAdmin），並於 `.env.example` 補齊 `APP_PORT` 與 `ConnectionStrings__DefaultConnection` 範本
- 新增 GitHub Actions CI 工作流程 `.github/workflows/ci.yml`，自動執行 .NET 10 Release 建置、離線自動化測試（含 `.trx` 報表留存）與 Docker 映像建置驗證
- 新增 `docs/RELEASE_v1.0.0.md` 正式交付文件（含 Release Notes、AC01–AC12 驗收對照、第 11 節定案紀錄、Known Limitations 與 `v1.0.0` Tag 流程）並更新 `README.md` Docker 一鍵啟動說明
- 修復 Linux 跨平台 PDF 匯出與檔名清理相容性：`QuestPdfReportExporter` 正式串接 `PdfFallbackFontFamilies`（`Noto Sans CJK TC`）字型回退鏈並統一過濾跨平台不安全檔名字元

### UI - 系統健康狀態改為 Dialog 彈窗呈現
- 更新 `Views/Shared/_Layout.cshtml` 與 `Views/Home/Index.cshtml`，將導覽列（桌面／手機版）及首頁狀態卡片之「系統健康狀態」按鈕改為開啟原生 `<dialog>` 彈窗，不再另開新分頁
- 於 `wwwroot/js/site.js` 新增 `/health` 即時載入邏輯，顯示整體健康狀態、各項檢查項目（PostgreSQL 資料庫、LLM 服務設定、回應時間與說明）、可摺疊原始 JSON 回應，並支援「重新檢查」與點擊背景遮罩關閉

### Phase 8 - 系統測試及驗收
- 於 `Program.cs` 匯出 `public partial class Program;` 並於測試專案安裝 `Microsoft.AspNetCore.Mvc.Testing`（`10.0.0`），建立完整 ASP.NET Core MVC 測試伺服器基礎設施
- 補齊 SRS 第 9 節例外處理與可靠性自動化測試：擴充 `ResearchOrchestratorTests`（0 筆來源資料不足不產出不實報告、任務中斷取消、未預期例外），並新增 `ResearchWorkerServiceTests`（啟動中斷任務復原與佇列異常隔離）與 `DatabaseFailureHandlingTests`（資料庫連線失敗友善降級且不宣稱保存成功）
- 新增 `MultiAgentPipelineIntegrationTests`，串接真實 `ResearchAgent`、`AnalysisAgent`（去重與高/中/低可信度評分）、`ReportAgent`、`MarkdownReportRenderer` 與 `QuestPdfReportExporter`，驗證完整成功與部分來源失敗（`PartiallyCompleted`）雙管線流程
- 新增 `WebApplicationEndToEndTests`（基於 `WebApplicationFactory<Program>`），自動化驗收 SRS AC01–AC12（無登入操作、CSRF 表單送出、背景任務執行、進度階段與百分比輪詢、報告與引用檢視、PDF 匯出、歷史查詢與刪除、匿名識別碼持久性與跨瀏覽器隔離、`/health` 檢查）
- 完成 106 項離線自動化測試全數通過、Docker PostgreSQL 健康檢查與免金鑰公開資料來源整合測試通過，並更新 `README.md` 測試與設定文件

### Phase 7 - 整合研究進度顯示及歷史紀錄
- 更新 `ResearchSession` 與 `AppDbContext` 新增必填匿名識別碼欄位 `client_id`（`varchar(128)`）及複合索引 `ix_research_sessions_client_id_created_at`，並建立 `AddClientIdToResearchSessions` EF Core Migration（同步清除 Phase 1–6 測試階段無主舊紀錄）
- 新增 `Options/ClientIdentityOptions.cs`、`Services/Identity/IClientIdentityService` / `ClientIdentityService` 與 `wwwroot/js/client-identity.js`，以 256-bit 密碼學高熵亂數實作 Browser `localStorage` + 同源 Cookie 雙軌同步與 `X-Client-Id` Header 支援，符合 FR26、NFR07 與 AC12
- 重構 `IResearchHistoryService` / `ResearchHistoryService` 強制全面套用 `clientId` 存取隔離，新增關鍵字搜尋、狀態篩選、批次狀態查詢（`GetSessionStatusesAsync`）與系統重啟中斷任務復原（`RecoverInterruptedSessionsAsync`），並整合至 `ResearchWorkerService` 與 `ResearchOrchestrator` 階段進度常數
- 更新 `HomeController`、`ResearchController`（新增 `/Research/Statuses` 批次輪詢 API 與 `/Research/Retry` 失敗重新研究端點）、`ViewModels/ResearchViewModels.cs` 與 `Program.cs` DI 註冊
- 新增 `ClientIdentityServiceTests` 與 `ResearchControllerPhase7Tests` 並擴充 `ResearchHistoryServiceTests`、`MarkdownReportRendererTests` 與 `ResearchControllerExportPdfTests`，全專案 91 項離線單元測試全數通過

### Phase 6 - 實作 Report Agent 及 PDF 匯出
- 安裝 `Markdig`（1.6.0）與 `QuestPDF`（2026.9.2），新增 `Options/ReportOptions.cs` 與 `appsettings.json` 之 `Report` 組態區段
- 建立 `Services/Reporting/` 模組：實作 `IReportMarkdownPostProcessor` / `ReportMarkdownPostProcessor`（外層圍欄剝除、H1 補齊、確定性「資料來源引用」表格附加與空資料警語）並強化 `Agents/ReportAgent.cs`（FR15–FR19 動態章節與行內引用 Prompt、有效來源排序與上限控管）
- 實作 `IMarkdownReportRenderer` / `MarkdownReportRenderer`（透過 `Markdig` 啟用 GFM 擴充與 `DisableHtml()` 防 XSS，自動增強 Bootstrap 表格樣式與外部連結 `target="_blank" rel="noopener noreferrer"`）
- 實作 `IReportPdfExporter` / `QuestPdfReportExporter`（純 .NET A4 專業研究報告 PDF 匯出，支援繁體中文系統字體與自訂字體檔、首頁資訊卡、部分完成提醒、Markdown AST 表格／清單／引用／程式碼區塊／可點擊超連結與頁首頁尾頁碼）
- 更新 `ResearchController`（`Detail` 注入安全 HTML 與新增 `ExportPdf` 端點，含匯出失敗保留原始報告之例外處理）、`ResearchDetailViewModel`、`Views/Research/Detail.cshtml`、`Views/Research/History.cshtml`、`wwwroot/css/site.css` 與 `Program.cs` DI 註冊
- 新增 `ReportMarkdownPostProcessorTests`、`ReportAgentTests`、`MarkdownReportRendererTests`、`QuestPdfReportExporterTests` 與 `ResearchControllerExportPdfTests`，全專案 76 項離線單元測試全數通過

### Refactor - MVC 分層優化
- 移除 `Controllers/HomeController.cs` 對 `AppDbContext` 的直接依賴，改由 `IResearchHistoryService` 檢查資料庫連線狀態，落實 Controller 不直接接觸資料庫的分層原則
- 於 `IResearchHistoryService` / `ResearchHistoryService` 新增 `CanConnectAsync` 方法，並於 `ResearchHistoryServiceTests` 補齊對應單元測試

### Phase 5 - 實作 Analysis Agent
- 新增 `Options/AnalysisOptions.cs` 與 `appsettings.json` 之 `Analysis` 組態區段，並擴充 `AgentContracts.cs`（`AnalysisResult.RecentDevelopments` 與 `AnalyzedSourceItem` 可信度依據與重複對應索引）
- 建立 `Services/Analysis/` 確定性前處理模組：實作 `ICredibilityEvaluator` / `CredibilityEvaluator`（網域權威、來源類型、時效性與完整度多維評分及 LLM 校準護欄）與 `ISourceDeduplicator` / `SourceDeduplicator`（URL 正規化、標題媒體後綴清理與中英文 2-gram/Token Jaccard 相似度三層去重）
- 重構 `Agents/AnalysisAgent.cs` 為確定性前處理 + 兩階段 LLM 分析管線（Stage A 分批來源摘要、語意去重補充與可信度校準；Stage B 僅採非重複有效來源產出執行摘要、FR16 最新消息整理與 FR17–FR19 技術分析/比較/趨勢），並具備保底保留有效來源與空資料防護機制
- 更新 `Agents/ReportAgent.cs` 串接 `RecentDevelopments` 與有效來源排序、`Program.cs` 註冊分析服務，以及 `Views/Research/Detail.cshtml` 顯示有效/重複與高/中/低可信度統計徽章
- 新增 `CredibilityEvaluatorTests`、`SourceDeduplicatorTests` 與 `AnalysisAgentTests`，全專案 58 項離線單元測試全數通過

### Phase 4 - 實作 Research Agent 資料蒐集
- 安裝 `System.ServiceModel.Syndication`、`HtmlAgilityPack` 與 `Microsoft.Extensions.Http.Resilience`，並新增 `Options/ResearchDataSourcesOptions.cs`、`appsettings.json` 與 `.env.example` 資料來源組態
- 建立資料來源抽象介面（`ISourceCollector`、`IWebSearchClient`）與共用工具（`SourceUrlClassifier`、`HtmlSnippetCleaner`、`SourceQueryBuilder`）
- 實作 Tavily 網路搜尋引擎用戶端（`TavilyWebSearchClient`），並透過 `IWebSearchClient` 介面保留未來抽換擴充彈性
- 實作六大 SAP 資料來源蒐集器：`SapHelpPortalCollector`、`SapRssSourceCollector`、`StackOverflowSourceCollector`、`GoogleNewsRssCollector`、`YouTubeSourceCollector`（YouTube Data API v3 / 搜尋 API / 官方頻道 RSS 三層降級）與 `WebSearchSourceCollector`
- 重構 `ResearchAgent` 為平行多來源真實蒐集引擎，實作跨來源 URL 去重、FR09 近期資料優先與歷史補充、FR10 單一來源失敗容錯隔離，並更新 `ResearchOrchestrator`、`Program.cs`（含 Polly 韌性 HttpClient）與 `Views/Research/Detail.cshtml` 部分失敗提醒樣式
- 新增 `SourceUtilitiesTests`、`SourceCollectorsTests`、`ResearchAgentTests` 與 `DataSourcesIntegrationTests`，通過 45 項離線單元測試與免金鑰真實公開來源整合測試

### Phase 3 - 串接 LLM API，建立 Agent 架構
- 於 `docker-compose.yml` 新增 `pgadmin`（`dpage/pgadmin4`）Web 資料庫管理介面與持久化 Volume，並更新 `.env.example` 與 `README.md`
- 安裝 `Microsoft.Extensions.AI`、`Microsoft.Extensions.AI.OpenAI`（v11.0.1）、`Azure.AI.OpenAI`（v2.1.0）、`Google.GenAI`（v2.2.0）與 `DotNetEnv`，新增 `Options/LlmOptions.cs` 支援 Azure OpenAI、Google AI Studio 原生 Gemini（含 Function Calling）、vLLM、OpenAI 與 OpenRouter 切換
- 建立 `ILlmClientService` / `LlmClientService`、`LlmUnavailableException` 與 `LlmConfigurationHealthCheck`，提供統一文字與 JSON 呼叫、暫時性錯誤指數退避重試與未設定金鑰防護
- 建立 Agent 資料契約（`AgentContracts`）與三種 Agent 介面及實作（`ResearchAgent`、`AnalysisAgent`、`ReportAgent`）
- 建立 `ResearchOrchestrator`、`ResearchTaskQueue`（Channel）與 `ResearchWorkerService`（BackgroundService），實作 5 階段背景研究流程與即時進度寫回 PostgreSQL
- 整合 `ResearchController` 背景啟動與 `/Research/Status/{id}` 進度輪詢 API，更新首頁 LLM 狀態顯示與詳情頁即時進度條
- 新增 `LlmClientServiceTests`、`ResearchOrchestratorTests`、`ResearchTaskQueueTests` 與 `LlmProviderIntegrationTests`，通過 20 項離線單元測試與 3 項真實 LLM（Azure OpenAI / Gemini / vLLM）整合測試

### Phase 2 - 建立資料庫及歷史研究紀錄功能
- 建立符合 1NF–3NF 之精簡 2 表領域模型（`ResearchSession`、`ResearchSource`）與相關列舉（`ResearchEnums`）
- 更新 `Data/AppDbContext.cs` 並建立本地 `dotnet-ef` 工具清單與 `InitialCreate` EF Core Migration，套用至 PostgreSQL
- 新增 `IResearchHistoryService` / `ResearchHistoryService`，實作研究紀錄建立、歷史列表、詳情查詢、單筆刪除與全部清除功能
- 新增 `ResearchController` 與 `Views/Research/History.cshtml`、`Views/Research/Detail.cshtml`，開放首頁主題送出表單與最近 3 筆紀錄顯示
- 新增 xUnit 單元測試專案（`tests/myFirstDotnetProject.Tests`）並通過單元測試與 PostgreSQL 端對端驗證

### Phase 1 - 建立 ASP.NET Core MVC 專案及 Docker PostgreSQL
- 新增 `docker-compose.yml` 與 `.env.example`，建置具持久化 Volume 與健康檢查的 PostgreSQL 17 容器
- 安裝 EF Core / Npgsql 10 套件（`Npgsql.EntityFrameworkCore.PostgreSQL`、`Microsoft.EntityFrameworkCore.Design`、`Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`）
- 建立 `Data/AppDbContext.cs`、模組化專案目錄骨架（`Services`、`Orchestrator`、`Agents`、`ViewModels`）與 `/health` 健康檢查端點
- 更新 `HomeController` 與 Razor Views 為 SAP Intelligence Hub 繁體中文首頁骨架（含 PostgreSQL 連線狀態顯示）
- 更新 `.gitignore` 與 `README.md` 開發環境啟動說明
