# SAP Intelligence Hub — 需求追溯矩陣（Requirements Traceability Matrix）

- **對應版本**：`v1.0.0`
- **更新日期**：2026-12-04
- **需求依據**：[PLAN.md](../PLAN.md)（SRS v1.0）
- **相關文件**：[USE_CASES.md](./USE_CASES.md)、[UML.md](./UML.md)、[RELEASE_v1.0.0.md](./RELEASE_v1.0.0.md)
- **測試專案**：`tests/myFirstDotnetProject.Tests`（23 個測試檔案、97 個 `[Fact]`／`[Theory]` 方法）

本矩陣把 SRS 中的每一條需求對應到使用案例、實作位置與驗證它的自動化測試，用來證明需求都有實作且有被驗證，並找出尚未驗證的缺口。

**驗證狀態圖例**

| 符號 | 意義 |
| --- | --- |
| ✅ | 有自動化測試直接驗證需求行為 |
| ✅ 人工 | 由專案負責人人工驗收通過，紀錄見第 7 節 |
| ⚠️ | 只有部分或間接驗證（例如只驗證結構、只驗證終值），或需要人工檢查 |
| ❌ | 沒有自動化測試，也沒有正式的人工驗證紀錄 |

> 測試名稱寫成 `測試類別.測試方法`。測試類別的檔名同名，位於 `tests/myFirstDotnetProject.Tests/`。

---

## 1. 使用者需求 → 功能需求 → 使用案例

| 使用者需求 | 內容 | 功能需求 | 使用案例 |
| --- | --- | --- | --- |
| UR01 | 不需登入即可進入系統 | FR26 | UC01、UC06 |
| UR02 | 輸入 SAP 研究主題 | FR01、FR02、FR03 | UC01、UC02 |
| UR03 | 查看研究執行進度 | FR21、FR22、FR23 | UC03 |
| UR04 | 查看完整研究報告 | FR14–FR19 | UC04 |
| UR05 | 查看研究資料來源 | FR08、FR12、FR13 | UC04 |
| UR06 | 匯出 PDF 報告 | FR20 | UC05 |
| UR07 | 查看歷史研究紀錄 | FR24、FR25、FR26 | UC06 |

---

## 2. 功能需求追溯（FR01–FR26）

### 2.1 研究主題管理

| 需求 | 名稱 | 使用案例 | 實作位置 | 驗證測試 | 狀態 |
| --- | --- | --- | --- | --- | --- |
| FR01 | 研究主題輸入 | UC01 | `Views/Home/Index.cshtml`、`CreateResearchInputModel`（必填、2–300 字元）、`ResearchController.Create` | `WebApplicationEndToEndTests.Create_WithInvalidTopic_ShouldRejectAndRedirectHome`<br>`ResearchHistoryServiceTests.CreateSessionAsync_ShouldTrimTopicBindClientIdAndSetInitialPendingState` | ✅ |
| FR02 | 研究任務規劃 | UC02 | `ResearchOrchestrator.PlanTopicAsync`（LLM 產生 `ResearchPlan`，欄位缺漏時套用預設值） | `ResearchOrchestratorTests.ExecuteAsync_WhenAllAgentsSucceed_ShouldCompleteSessionAndPersistReportAndSources` | ✅ |
| FR03 | 研究任務立即執行 | UC01、UC07 | `ResearchTaskQueue`、`ResearchWorkerService`、`ResearchController.Create` / `Retry` | `ResearchTaskQueueTests.EnqueueAndDequeue_ShouldPreserveFifoOrder`<br>`ResearchWorkerServiceTests.StartAsync_ShouldRecoverInterruptedSessionsAndProcessQueuedTasks`<br>`ResearchControllerPhase7Tests.Retry_ShouldCreateNewSessionWithSameTopicAndEnqueueIt` | ✅ |

### 2.2 Multi-Agent 協作

| 需求 | 名稱 | 使用案例 | 實作位置 | 驗證測試 | 狀態 |
| --- | --- | --- | --- | --- | --- |
| FR04 | Research Agent | UC02 | `Agents/ResearchAgent.cs` | `ResearchAgentTests`（3 個方法）<br>`DataSourcesIntegrationTests.ResearchAgent_ZeroKeyPublicSources_ShouldCollectRealSapSources` | ✅ |
| FR05 | Analysis Agent | UC02 | `Agents/AnalysisAgent.cs` | `AnalysisAgentTests.AnalyzeAsync_TwoStagePipeline_ShouldDeduplicateCalibrateAndExcludeDuplicatesFromDeepAnalysis`<br>`AnalysisAgentTests.AnalyzeAsync_WhenSourcesExceedBatchSize_ShouldSplitStageAIntoMultipleBatches` | ✅ |
| FR06 | Report Agent | UC02 | `Agents/ReportAgent.cs` | `ReportAgentTests.GenerateReportAsync_ShouldFilterDuplicatesAndFailuresSortByCredibilityAndIncludeAllAnalysisSections` | ✅ |
| FR07 | Agent 協調管理 | UC02 | `Orchestrator/ResearchOrchestrator.cs` | `ResearchOrchestratorTests`（7 個方法）<br>`MultiAgentPipelineIntegrationTests.FullMultiAgentPipeline_ShouldDeduplicateEvaluateCredibilityGenerateReportAndExportPdf` | ✅ |

### 2.3 資料蒐集

| 需求 | 名稱 | 使用案例 | 實作位置 | 驗證測試 | 狀態 |
| --- | --- | --- | --- | --- | --- |
| FR08 | 多來源蒐集 | UC02 | `Services/DataSources/Collectors/*`（6 個）、`SourceQueryBuilder`、`SourceUrlClassifier`、`TavilyWebSearchClient` | `SourceCollectorsTests`（9 個方法，每個來源至少一個）<br>`SourceUtilitiesTests.Classify_ShouldMapKnownDomainsCorrectly`<br>`SourceUtilitiesTests.SourceQueryBuilder_ShouldEnsureSapPrefixAndScoreRelevance` | ✅ |
| FR09 | 資料時間篩選 | UC02 | `ResearchAgent`、`ResearchDataSourcesOptions`（`RecentDaysWindow = 365`、`MinRecentSourcesBeforeHistoricalFallback = 3`） | `ResearchAgentTests.CollectAsync_ShouldPrioritizeRecentAndIncludeHistoricalOnlyWhenRecentInsufficient` | ✅ |
| FR10 | 來源失敗處理 | UC02 | `ResearchAgent`（`HasPartialFailures`）、`ResearchOrchestrator`（PartiallyCompleted） | `ResearchAgentTests.CollectAsync_WhenOneCollectorFails_ShouldContinueOthersAndMarkPartialFailure`<br>`SourceCollectorsTests.SapHelpPortalCollector_WhenHttpFails_ShouldReturnFailedBatchWithoutThrowing`<br>`ResearchOrchestratorTests.ExecuteAsync_WhenPartialSourceFailuresOccur_ShouldMarkPartiallyCompleted`<br>`MultiAgentPipelineIntegrationTests.FullMultiAgentPipeline_WhenSomeCollectorsFail_ShouldPartiallyCompleteAndStillExportPdf` | ✅ |
| FR11 | 資料去重 | UC02 | `ResearchAgent`（網址去重）、`SourceDeduplicator`（網址與標題相似度）、`AnalysisAgent`（LLM 判斷） | `SourceDeduplicatorTests`（4 個方法，含中文標題與避免誤判）<br>`SourceUtilitiesTests.NormalizeUrlForDeduplication_ShouldStripTrackingParamsAndTrailingSlash`<br>`ResearchAgentTests.CollectAsync_ShouldDeduplicateUrlsAndKeepRicherItem`<br>`AnalysisAgentTests.AnalyzeAsync_WhenAllSourcesMarkedDuplicateByLlm_ShouldKeepBestSourceActive` | ✅ |
| FR12 | 可信度評估（高／中／低） | UC02、UC04 | `CredibilityEvaluator`（規則基準 + LLM 校準，限制升降級幅度） | `CredibilityEvaluatorTests`（4 個方法） | ✅ |
| FR13 | 資料引用 | UC02、UC04 | `ResearchSource.Url` / `PublishedAt`、`ReportMarkdownPostProcessor`（確定性引用表） | `ReportMarkdownPostProcessorTests.Process_ShouldReplaceTrailingLlmReferencesWithDeterministicTable`<br>`ResearchHistoryServiceTests.GetSessionDetailAsync_ShouldIsolateByClientIdAndOrderSources` | ✅ |

### 2.4 研究報告

| 需求 | 名稱 | 使用案例 | 實作位置 | 驗證測試 | 狀態 |
| --- | --- | --- | --- | --- | --- |
| FR14 | 報告產生 | UC02、UC04 | `ReportAgent`、`MarkdownReportRenderer`、`Views/Research/Detail.cshtml` | `ReportAgentTests`（2 個方法）<br>`MarkdownReportRendererTests`（3 個方法）<br>`ResearchControllerExportPdfTests.Detail_WhenReportMarkdownExists_ShouldPopulateSafeReportHtml` | ✅ |
| FR15 | 動態報告章節 | UC02 | `ResearchPlan.RecommendedSections`（LLM 依主題建議）、`ReportAgent` | `ReportAgentTests.GenerateReportAsync_ShouldFilterDuplicatesAndFailuresSortByCredibilityAndIncludeAllAnalysisSections`<br>`ReportMarkdownPostProcessorTests.Process_ShouldIgnoreH2InsideFencedCodeBlocksWhenExtractingHeadings` | ⚠️ 只驗證章節有被帶入與擷取，未驗證不同主題產生不同章節 |
| FR16 | 最新消息整理 | UC02 | `AnalysisResult.RecentDevelopments` | 同 FR15 第一個測試（段落存在）＋人工驗收（內容品質） | ✅ 人工 |
| FR17 | 技術分析 | UC02 | `AnalysisResult.TechnicalAnalysis` | 同上 | ✅ 人工 |
| FR18 | 技術比較 | UC02 | `AnalysisResult.TechnicalComparison` | 同上 | ✅ 人工 |
| FR19 | 趨勢分析 | UC02 | `AnalysisResult.TrendAnalysis` | 同上 | ✅ 人工 |
| FR20 | PDF 匯出 | UC05 | `QuestPdfReportExporter`、`ResearchController.ExportPdf` | `QuestPdfReportExporterTests`（3 個方法，含繁體中文與表格）<br>`ResearchControllerExportPdfTests`（4 個 ExportPdf 方法） | ✅ |

### 2.5 研究進度管理

| 需求 | 名稱 | 使用案例 | 實作位置 | 驗證測試 | 狀態 |
| --- | --- | --- | --- | --- | --- |
| FR21 | 階段顯示 | UC03 | `ResearchController.Status` / `Statuses`、`wwwroot/js/research-progress.js`、`ResearchStage.ToDisplayName()` | `ResearchHistoryServiceTests.GetSessionStatusesAsync_ShouldReturnOnlyOwnedSessionsWithStageNumbers`<br>`ResearchControllerPhase7Tests.Statuses_ShouldReturnBatchStatusesForOwnedSessionsOnly`<br>`WebApplicationEndToEndTests.AnonymousUser_FullResearchLifecycle_ShouldSatisfyAcceptanceCriteria` | ✅ |
| FR22 | 百分比顯示 | UC03 | `ResearchOrchestrator`（15／35／55／60／80／85／100）、`ck_research_sessions_progress_range` | `ResearchOrchestratorTests.ExecuteAsync_WhenAllAgentsSucceed_ShouldReportStageAndProgressInOrder`（各 Agent 被呼叫時的階段與百分比依序為 35、60、85，最終 100，且嚴格遞增） | ✅ 15%（分析主題）與階段內的 55%、80% 未單獨斷言 |
| FR23 | 研究狀態管理 | UC02、UC03 | `ResearchStatus`、`ResearchOrchestrator`、`ResearchHistoryService.RecoverInterruptedSessionsAsync` | `ResearchOrchestratorTests`（涵蓋 Completed、PartiallyCompleted、Failed 各情境）<br>`ResearchHistoryServiceTests.RecoverInterruptedSessionsAsync_ShouldMarkPendingAndRunningAsFailedOnly` | ✅ |

### 2.6 歷史研究紀錄

| 需求 | 名稱 | 使用案例 | 實作位置 | 驗證測試 | 狀態 |
| --- | --- | --- | --- | --- | --- |
| FR24 | 紀錄保存 | UC01、UC02 | `ResearchHistoryService.CreateSessionAsync`、`AppDbContext`、PostgreSQL | `ResearchHistoryServiceTests.CreateSessionAsync_ShouldTrimTopicBindClientIdAndSetInitialPendingState`<br>`ResearchOrchestratorTests.ExecuteAsync_WhenAllAgentsSucceed_ShouldCompleteSessionAndPersistReportAndSources` | ✅ |
| FR25 | 紀錄查閱 | UC06 | `ResearchController.History`（關鍵字、狀態篩選）、`ResearchHistoryService.GetHistoryAsync`、`Views/Research/History.cshtml` | `ResearchHistoryServiceTests.GetHistoryAsync_ShouldIsolateByClientIdOrderDescendingAndRespectFilters`<br>`ResearchControllerPhase7Tests.History_ShouldPassFiltersAndPreserveTotalCount` | ✅ |
| FR26 | 匿名識別 | UC01、UC06 | `ClientIdentityService`（Header 優先、Cookie 次之）、`wwwroot/js/client-identity.js` | `ClientIdentityServiceTests`（5 個方法）<br>`WebApplicationEndToEndTests.ClientIdentity_AcrossRequestsAndClients_ShouldPersistAndIsolate` | ✅ |

### 2.7 SRS 以外的延伸功能

這些功能來自 SRS 第 11 節「尚待確認事項」的定案，或實作階段新增，沒有 FR 編號。

| 功能 | 使用案例 | 實作位置 | 驗證測試 | 狀態 |
| --- | --- | --- | --- | --- |
| 重新執行研究 | UC07 | `ResearchController.Retry` | `ResearchControllerPhase7Tests.Retry_ShouldCreateNewSessionWithSameTopicAndEnqueueIt` | ✅ |
| 單筆刪除、全部清除（Open Issue 1） | UC08 | `ResearchController.Delete` / `ClearAll`、`ResearchHistoryService.DeleteSessionAsync` / `ClearAllHistoryAsync` | `ResearchHistoryServiceTests.DeleteAndClearAll_ShouldOnlyAffectOwnedClientSessions` | ✅ |
| 系統健康狀態 | UC09 | `/health`（`postgresql`、`llm` 兩項檢查）、`LlmConfigurationHealthCheck`、`_Layout.cshtml` 對話框 | `WebApplicationEndToEndTests.HealthEndpoint_ShouldReturnStructuredJsonWithPostgresAndLlmChecks` | ✅ |
| 多家 LLM 提供者（Open Issue 3） | UC02 | `LlmClientService`、`LlmOptions` | `LlmClientServiceTests`（10 個方法）<br>`LlmProviderIntegrationTests`（3 個方法，需真實金鑰） | ✅ |

---

## 3. 非功能需求追溯（NFR01–NFR10）

| 需求 | 類別 | 實作／證據 | 驗證方式 | 狀態 |
| --- | --- | --- | --- | --- |
| NFR01 | 易用性 | 單一輸入框首頁、中文狀態標籤、確認對話框 | 人工驗收 | ✅ 人工 |
| NFR02 | 效能（顯示階段與百分比） | `Status` / `Statuses` API、`research-progress.js` 輪詢與失敗退避 | FR21、FR22 的測試 | ⚠️ 只驗證有顯示，未量測回應時間或研究總耗時 |
| NFR03 | 可靠性 | 來源失敗仍繼續、資料庫失敗時不崩潰 | FR10 的測試<br>`DatabaseFailureHandlingTests`（5 個方法） | ✅ |
| NFR04 | 可追溯性 | 確定性來源引用表、來源網址與日期 | FR13 的測試 | ✅ |
| NFR05 | 可維護性 | 所有 Agent、Collector、服務皆以介面注入（見 [UML.md 系統架構圖](./UML.md#2-系統架構圖)） | 設計審查（人工驗收）；單元測試以假物件替換介面，間接證明可替換 | ✅ 人工 |
| NFR06 | 相容性（桌面與手機） | Tailwind 響應式樣式（`sm:`、`lg:` 斷點） | 人工驗收 | ✅ 人工 |
| NFR07 | 安全性（識別碼不可猜測） | 64 字元十六進位隨機識別碼、跨瀏覽器隔離、防偽權杖、安全 HTML 渲染 | `ClientIdentityServiceTests.IsValidClientId_ShouldEnforceEntropyLengthAndCharset`<br>`ClientIdentityServiceTests.GetOrCreateClientId_WhenMissing_ShouldGenerate64HexAndSetCookie`<br>`ResearchControllerPhase7Tests.Status_WhenAccessedByAnotherClient_ShouldReturnNotFound`<br>`MarkdownReportRendererTests.RenderToHtml_ShouldNeutralizeRawScriptTagsAndJavascriptLinks` | ✅ |
| NFR08 | 資料持久性（PostgreSQL） | EF Core + PostgreSQL、Docker volume `postgres_data` | `WebApplicationEndToEndTests.ClientIdentity_AcrossRequestsAndClients_ShouldPersistAndIsolate`（重新開啟後取回紀錄） | ⚠️ 自動化測試使用 InMemory 資料庫，未對真實 PostgreSQL 驗證 |
| NFR09 | 語言（繁體中文） | 各 Agent 系統提示要求繁體中文並保留英文術語、PDF 繁中字型 | `QuestPdfReportExporterTests.Export_WithRichTraditionalChineseMarkdownAndTables_ShouldGenerateValidPdfBytes`＋人工驗收（報告語言品質） | ✅ 人工 |
| NFR10 | 研究品質（標準蒐集深度） | `ResearchDataSourcesOptions`、`AnalysisOptions` 的筆數與批次設定 | 人工驗收 | ✅ 人工 |

---

## 4. 例外處理追溯（SRS 第 9 節）

| 情況 | 要求的處理 | 使用案例流程 | 驗證測試 | 狀態 |
| --- | --- | --- | --- | --- |
| AI API 無法使用 | 顯示錯誤，不產生虛假結果 | UC02 替代流程 1a | `ResearchOrchestratorTests.ExecuteAsync_WhenLlmUnavailable_ShouldMarkFailedWithoutFabricatedReport`<br>`AnalysisAgentTests.AnalyzeAsync_WhenLlmUnavailable_ShouldPropagateException`<br>`LlmClientServiceTests.CompleteAsync_WhenNotConfigured_ShouldThrowLlmUnavailableException`<br>`LlmClientServiceTests.CompleteAsync_WhenTransientErrorOccurs_ShouldRetryAndSucceed` | ✅ |
| 資料來源無法取得 | 繼續其他來源並標示失敗 | UC02 替代流程 2a | FR10 的測試 | ✅ |
| 搜尋不到相關資料 | 顯示資料不足，不產生不實結論 | UC02 替代流程 2b、6b | `ResearchOrchestratorTests.ExecuteAsync_WhenNoSourcesFound_ShouldMarkFailedWithoutFabricatedReport`<br>`AnalysisAgentTests.AnalyzeAsync_WhenSourcesEmpty_ShouldReturnInsufficientDataWithoutCallingLlm`<br>`ReportAgentTests.GenerateReportAsync_WhenNoValidSources_ShouldStillProduceSafeReport`<br>`ReportMarkdownPostProcessorTests.Process_WhenNoActiveSources_ShouldAppendDataLimitationNoticeWithoutFabrication` | ✅ |
| 研究任務中斷 | 標示失敗或部分完成 | UC02「任務被取消」、「應用程式重新啟動」 | `ResearchOrchestratorTests.ExecuteAsync_WhenCancelled_ShouldMarkFailedWithInterruptedMessage`<br>`ResearchOrchestratorTests.ExecuteAsync_WhenUnexpectedExceptionOccurs_ShouldMarkFailedGracefully`<br>`ResearchHistoryServiceTests.RecoverInterruptedSessionsAsync_ShouldMarkPendingAndRunningAsFailedOnly` | ✅ |
| PDF 匯出失敗 | 顯示錯誤，保留原始報告 | UC05 替代流程 2b、3a | `ResearchControllerExportPdfTests.ExportPdf_WhenExporterThrows_ShouldRedirectToDetailAndPreserveOriginalReport`<br>`ResearchControllerExportPdfTests.ExportPdf_WhenReportNotGenerated_ShouldRedirectToDetailWithErrorMessage`<br>`QuestPdfReportExporterTests.Export_WhenReportMarkdownIsEmpty_ShouldThrowInvalidOperationException` | ✅ |
| 資料重複 | 自動辨識並合併或排除 | UC02 主要流程 2、4 | FR11 的測試 | ✅ |
| 資料庫連線失敗 | 顯示錯誤，不宣稱已保存 | UC01 替代流程 5a 等 | `DatabaseFailureHandlingTests.ResearchCreate_WhenDatabaseFails_ShouldNotEnqueueAndShouldNotClaimSaved`<br>`DatabaseFailureHandlingTests`（其餘 4 個方法：首頁、歷史頁、詳細頁與匯出、進度 API） | ✅ |

---

## 5. 驗收標準追溯（AC01–AC12）

| 驗收標準 | 驗收項目 | 對應需求 | 使用案例 | 狀態 |
| --- | --- | --- | --- | --- |
| AC01 | 研究主題輸入 | FR01、FR03 | UC01 | ✅ |
| AC02 | Agent 協作 | FR04–FR07 | UC02 | ✅ |
| AC03 | 資料蒐集 | FR08–FR10 | UC02 | ✅ |
| AC04 | 進度顯示 | FR21、FR22 | UC03 | ✅ |
| AC05 | 資料去重 | FR11 | UC02 | ✅ |
| AC06 | 可信度評估 | FR12 | UC02、UC04 | ✅ |
| AC07 | 研究報告 | FR14–FR19 | UC02、UC04 | ✅ 人工（內容品質） |
| AC08 | 資料引用 | FR13 | UC04 | ✅ |
| AC09 | PDF 匯出 | FR20 | UC05 | ✅ |
| AC10 | 歷史紀錄 | FR24、FR25 | UC06 | ✅ |
| AC11 | 無登入操作 | FR26 | UC01 | ✅ |
| AC12 | 資料持久性 | FR24、FR26、NFR08 | UC06 | ⚠️ 未對真實 PostgreSQL 驗證（同 NFR08） |

各驗收標準對應的測試類別見 [RELEASE_v1.0.0.md 第 2 節](./RELEASE_v1.0.0.md)；端對端的整體驗收由 `WebApplicationEndToEndTests.AnonymousUser_FullResearchLifecycle_ShouldSatisfyAcceptanceCriteria` 執行。

---

## 6. 覆蓋摘要與缺口

| 類別 | 總數 | ✅ 自動化 | ✅ 人工 | ⚠️ | ❌ |
| --- | --- | --- | --- | --- | --- |
| 功能需求 FR | 26 | 21 | 4 | 1 | 0 |
| 非功能需求 NFR | 10 | 3 | 5 | 2 | 0 |
| 例外處理 | 7 | 7 | 0 | 0 | 0 |
| 驗收標準 AC | 12 | 10 | 1 | 1 | 0 |

**建議補強（依優先順序）**

1. **NFR08／AC12**：新增一個以真實 PostgreSQL（例如 Testcontainers 或 CI 中的 `postgres` 服務）執行的整合測試，驗證寫入後重新建立 `DbContext` 仍可讀回。
2. **FR15**：新增測試，給兩個不同主題的 `ResearchPlan.RecommendedSections`，斷言報告的 H2 章節跟著改變。
3. **NFR02**：記錄一次典型研究的總耗時與 `Status` API 回應時間，作為效能基準。

---

## 7. 人工驗收紀錄

以下項目屬於品質或使用體驗類需求，無法以自動化測試判定，改由專案負責人人工驗收。

| 項目 | 檢查重點 | 結果 | 日期 |
| --- | --- | --- | --- |
| FR16–FR19 | 報告的最新消息、技術分析、技術比較、趨勢分析段落內容正確且與主題相關 | 通過 | 2026-12-04 |
| AC07 | 能依主題產生詳細分析 | 通過 | 2026-12-04 |
| NFR01 | 操作介面簡單易懂 | 通過 | 2026-12-04 |
| NFR05 | 模組化架構，可新增或修改 Agent（對照 [UML.md](./UML.md) 系統架構圖與類別圖） | 通過 | 2026-12-04 |
| NFR06 | 桌面與手機瀏覽器皆可正常使用 | 通過 | 2026-12-04 |
| NFR09 | 報告以繁體中文為主，保留英文技術名詞 | 通過 | 2026-12-04 |
| NFR10 | 蒐集深度兼顧研究完整度與執行時間 | 通過 | 2026-12-04 |
