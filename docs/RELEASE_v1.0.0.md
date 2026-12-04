# SAP Intelligence Hub — Release Notes (`v1.0.0`)

- **版本**：`v1.0.0`
- **發布日期**：2026-12-04
- **需求依據**：[PLAN.md](../PLAN.md)（SRS v1.0）
- **技術棧**：ASP.NET Core MVC (.NET 10)、PostgreSQL 17 (Docker)、Entity Framework Core、Microsoft.Extensions.AI、Markdig、QuestPDF

---

## 1. 版本摘要（Highlights）

`v1.0.0` 完成 SRS 規劃之 **Phase 1 – Phase 8** 全數核心功能與容器化交付基礎設施：

- **免登入即時研究（UR01–UR03）**：進入首頁即可輸入 SAP 相關主題，由背景佇列（`ResearchTaskQueue` / `ResearchWorkerService`）即時執行並透過 `/Research/Status/{id}` 與 `/Research/Statuses` 輪詢 5 階段進度與百分比。
- **Multi-Agent 協作管線（FR01–FR07）**：由 `ResearchOrchestrator` 統一協調 `ResearchAgent`（平行多來源蒐集）、`AnalysisAgent`（確定性規則 + 兩階段 LLM 摘要／去重／深度分析）與 `ReportAgent`（動態章節與確定性引用表補齊）。
- **六大資料來源與容錯（FR08–FR10、DS01–DS06）**：內建免金鑰公開來源（SAP Help Portal、SAP RSS、Stack Overflow、Google News RSS、YouTube 官方頻道 RSS）及選配 Tavily / YouTube Data API v3，單一來源失敗不中斷整體任務並標示 `PartiallyCompleted`。
- **三層去重與可信度評級（FR11–FR13）**：結合 URL 正規化、中英文標題／摘要 Jaccard 相似度去重與網域權威／時效性基準評分（高、中、低三級）。
- **繁體中文研究報告與 PDF 匯出（FR14–FR20）**：安全 Markdown 渲染（禁用原生 HTML 防 XSS）與純 .NET QuestPDF A4 專業報告匯出（支援 Windows 微軟正黑體與 Linux `Noto Sans CJK TC`）。
- **匿名瀏覽器隔離與歷史紀錄（FR24–FR26、NFR07）**：256-bit 密碼學高熵識別碼採 `localStorage` + Cookie + `X-Client-Id` 同步，支援搜尋、狀態篩選、失敗重新研究、單筆刪除與全部清除。
- **一鍵容器化部署與 CI 品質閘門**：提供 Multi-stage `Dockerfile`、全端 `docker-compose.yml`（含啟動自動 EF Core Migration）與 GitHub Actions CI（Release 建置、106 項離線自動化測試與 Docker Image 建置驗證）。

---

## 2. SRS 驗收標準對照表（AC01–AC12）

| 編號 | 驗收項目 | 實作位置 | 對應自動化測試 |
| :--- | :--- | :--- | :--- |
| AC01 | 研究主題輸入 | `Views/Home/Index.cshtml`、`ResearchController.Create` | `WebApplicationEndToEndTests`、`ResearchControllerPhase7Tests` |
| AC02 | Agent 協作 | `ResearchOrchestrator`、`ResearchAgent`、`AnalysisAgent`、`ReportAgent` | `MultiAgentPipelineIntegrationTests`、`ResearchOrchestratorTests` |
| AC03 | 資料蒐集 | `Services/DataSources/Collectors/*`、`ResearchAgent` | `SourceCollectorsTests`、`ResearchAgentTests`、`DataSourcesIntegrationTests` |
| AC04 | 進度顯示 | `ResearchController.Status` / `Statuses`、`wwwroot/js/research-progress.js` | `WebApplicationEndToEndTests`、`ResearchControllerPhase7Tests` |
| AC05 | 資料去重 | `Services/Analysis/SourceDeduplicator.cs`、`AnalysisAgent` | `SourceDeduplicatorTests`、`AnalysisAgentTests` |
| AC06 | 可信度評估 | `Services/Analysis/CredibilityEvaluator.cs`、`AnalysisAgent` | `CredibilityEvaluatorTests`、`AnalysisAgentTests` |
| AC07 | 研究報告 | `ReportAgent`、`MarkdownReportRenderer`、`Views/Research/Detail.cshtml` | `ReportAgentTests`、`MarkdownReportRendererTests`、`MultiAgentPipelineIntegrationTests` |
| AC08 | 資料引用 | `ReportMarkdownPostProcessor`、`ResearchSource` | `ReportMarkdownPostProcessorTests`、`WebApplicationEndToEndTests` |
| AC09 | PDF 匯出 | `QuestPdfReportExporter`、`ResearchController.ExportPdf` | `QuestPdfReportExporterTests`、`ResearchControllerExportPdfTests` |
| AC10 | 歷史紀錄 | `ResearchHistoryService`、`Views/Research/History.cshtml` | `ResearchHistoryServiceTests`、`WebApplicationEndToEndTests` |
| AC11 | 無登入操作 | 全站免登入、`HomeController`、`ResearchController` | `WebApplicationEndToEndTests` |
| AC12 | 資料持久性 | `ClientIdentityService`、`wwwroot/js/client-identity.js`、PostgreSQL | `ClientIdentityServiceTests`、`WebApplicationEndToEndTests` |

---

## 3. SRS 第 11 節「尚待確認事項」v1.0 定案紀錄

| # | 項目 | v1.0 實作決策 |
| :-: | :--- | :--- |
| 1 | 歷史紀錄單筆刪除與全部清除 | **已實作**（含確認彈窗與 `clientId` 隔離） |
| 2 | 研究紀錄保存期限 | **暫無自動過期清除**，納入 `v1.1` Backlog |
| 3 | LLM API 採用方案 | **多 Provider 抽象**（`Microsoft.Extensions.AI`），支援 Azure OpenAI、Google Gemini 原生 SDK、vLLM、OpenAI、OpenRouter |
| 4 | 網路搜尋 API | 抽象 `IWebSearchClient`，預設免金鑰公開來源即可運作，選配 **Tavily** |
| 5 | YouTube 與 SAP 來源串接 | SAP Help Portal / SAP RSS / Stack Overflow / Google News RSS；YouTube 採 Data API v3 → 搜尋 API → 官方頻道 RSS 三層降級 |
| 6 | PDF 版面與格式 | 採 **QuestPDF** 產出 A4 專業排版（封面資訊卡、Markdown AST 表格／清單／引用／超連結、頁首頁尾頁碼） |
| 7 | Agent 執行與重試機制 | 背景 `Channel` 佇列 + `BackgroundService`；HTTP 採 Polly 韌性重試與熔斷；LLM 採指數退避重試；系統重啟自動將中斷任務標記失敗並提供「重新研究」 |

---

## 4. Known Limitations（已知限制）與 v1.1 Backlog

為清楚界定 `v1.0.0` 交付邊界，以下項目刻意未納入第一版，規劃於後續版本強化：

1. **背景任務單 Worker 串行處理**：目前 `ResearchWorkerService` 一次執行一筆研究任務，高併發情境下後續任務會排隊等待（v1.1 規劃改為有界佇列 + 可設定併發上限）。
2. **尚未內建 API Rate Limiting**：因免登入設計，公開對外環境部署時建議於反向代理層（如 Nginx / Cloudflare）或 v1.1 加入 ASP.NET Core Rate Limiter 限制每 IP / Client 建立頻率。
3. **尚未記錄 LLM Token 用量與成本估算**：目前僅記錄呼叫成功／失敗與日誌，未統計每次研究的 Token 消耗與預估費用。
4. **前端 Tailwind CSS 採 CDN 載入**：離線或封閉內網環境建議於 v1.1 改為建置期編譯之靜態 CSS。
5. **歷史紀錄分頁與自動過期清理**：目前列表一次回傳該瀏覽器所有紀錄，尚無分頁與 TTL 自動清理排程。
6. **反向代理與水平擴展**：若部署於反向代理（Nginx / Cloudflare）後方並以 HTTPS 對外，需補上 `UseForwardedHeaders` 以確保 Cookie `Secure` 屬性正確；若未來水平擴展多實例，建議改以 `dotnet ef migrations bundle` 於部署前獨立執行 Migration，而非於應用程式啟動時套用。

---

## 5. 版本凍結與發布指令（Release Tagging）

於確認所有變更與測試皆通過後，執行以下指令凍結 `v1.0.0`：

```powershell
# 1. 確認工作樹乾淨且測試與容器設定全數通過
git status
dotnet test tests/myFirstDotnetProject.Tests/myFirstDotnetProject.Tests.csproj --configuration Release --filter "Category!=Integration"
docker compose config --quiet

# 2. 建立 Annotated Tag 並推送（推送 v* Tag 將自動觸發 GitHub Actions CI）
git tag -a v1.0.0 -m "Release v1.0.0 - SAP Intelligence Hub 第一版正式交付"
git push origin main
git push origin v1.0.0
```
