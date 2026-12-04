# SAP Intelligence Hub — 使用案例描述（Use Case Specification）

- **對應版本**：`v1.0.0`
- **更新日期**：2026-12-04
- **需求依據**：[PLAN.md](../PLAN.md)（SRS v1.0）
- **相關文件**：[UML.md](./UML.md)（使用案例圖、循序圖、狀態圖）、[TRACEABILITY.md](./TRACEABILITY.md)（需求追溯矩陣）

本文件補充 [UML.md 第 1 節使用案例圖](./UML.md#1-使用案例圖) 中每個使用案例的前置條件、主要流程、替代流程與後置條件。流程依 `v1.0.0` 實際程式行為撰寫。

## 參與者

| 參與者 | 類型 | 說明 |
| --- | --- | --- |
| 使用者 | 主要參與者 | 以瀏覽器匿名使用系統，不需註冊或登入（UR01）。以 localStorage 中的 64 字元十六進位 `clientId` 識別。 |
| LLM 服務 | 次要參與者（外部系統） | Gemini、Azure OpenAI、OpenAI、vLLM 或 OpenRouter，負責主題規劃、分析與報告撰寫。 |
| 外部資料來源 | 次要參與者（外部系統） | SAP Help Portal、SAP RSS、Stack Overflow、Google News RSS、YouTube、Tavily Web Search。 |
| 背景工作服務 | 系統內部參與者 | `ResearchWorkerService`，從佇列取出任務並觸發 UC02。 |

## 使用案例總覽

| 編號 | 使用案例 | 主要參與者 | 對應需求 |
| --- | --- | --- | --- |
| UC01 | 輸入主題並啟動研究 | 使用者 | UR02、FR01、FR03、AC01、AC11 |
| UC02 | 執行 Multi-Agent 研究（被 UC01、UC07 包含） | 背景工作服務 | FR02、FR04–FR19、FR21–FR23、AC02–AC08 |
| UC03 | 查看研究進度 | 使用者 | UR03、FR21–FR23、AC04 |
| UC04 | 查看研究報告與來源 | 使用者 | UR04、UR05、FR13、FR14、AC07、AC08 |
| UC05 | 匯出 PDF 報告 | 使用者 | UR06、FR20、AC09 |
| UC06 | 查看與搜尋歷史紀錄 | 使用者 | UR07、FR24–FR26、AC10、AC12 |
| UC07 | 重新執行研究 | 使用者 | FR03、SRS 第 11 節定案 |
| UC08 | 刪除或清除紀錄 | 使用者 | SRS 第 11 節 Open Issue 1 定案 |
| UC09 | 查看系統健康狀態 | 使用者 | NFR03、NFR08 |

---

## UC01 輸入主題並啟動研究

| 欄位 | 內容 |
| --- | --- |
| 主要參與者 | 使用者 |
| 目標 | 送出一個 SAP 研究主題，讓系統在背景開始研究。 |
| 觸發 | 使用者在首頁輸入主題並按下送出。 |
| 前置條件 | 1. 使用者可連線至網站首頁（`/`）。<br>2. PostgreSQL 可連線。 |
| 後置條件（成功） | 1. `research_sessions` 新增一筆紀錄，`status = Pending`、`current_stage = NotStarted`、`progress_percentage = 0`，`client_id` 為使用者的識別碼。<br>2. 該紀錄編號已排入 `ResearchTaskQueue`，UC02 將接續執行。<br>3. 瀏覽器被導向該研究的詳細頁（`/Research/Detail/{id}`）。 |
| 後置條件（失敗） | 不新增紀錄、不排入佇列，並告知使用者紀錄**尚未保存**。 |

**主要流程**

1. 使用者開啟首頁；`client-identity.js` 從 localStorage 讀取 `clientId`，若沒有則由伺服器核發並寫入 Cookie。
2. 使用者輸入研究主題（例如「SAP S/4HANA Cloud 最新發展」）並送出表單（`POST /Research/Create`，附防偽權杖）。
3. 系統驗證主題：必填，長度 2–300 字元。
4. 系統以 `ClientIdentityService.GetOrCreateClientId()` 取得識別碼。
5. 系統呼叫 `ResearchHistoryService.CreateSessionAsync()`，去除主題前後空白後寫入資料庫。
6. 系統呼叫 `ResearchTaskQueue.EnqueueAsync(id)`。
7. 系統顯示「已建立並啟動研究任務 #id」訊息，導向詳細頁，接續 UC03。

**替代流程**

- **3a. 主題驗證失敗**：系統導回首頁並顯示驗證訊息（「請輸入 SAP 相關研究主題。」或「研究主題長度需介於 2 至 300 字元之間。」），流程結束。
- **5a. 資料庫寫入失敗**：系統記錄錯誤，**不排入佇列**，導回首頁並顯示「建立研究紀錄失敗（資料庫連線異常），紀錄尚未保存」，流程結束（SRS 第 9 節）。

**業務規則**

- BR01：全站不需登入（UR01、AC11）。
- BR02：研究紀錄只歸屬於建立它的 `clientId`。

---

## UC02 執行 Multi-Agent 研究

| 欄位 | 內容 |
| --- | --- |
| 主要參與者 | 背景工作服務（`ResearchWorkerService`） |
| 次要參與者 | LLM 服務、外部資料來源 |
| 目標 | 對一筆 Pending 研究完成規劃、蒐集、分析與報告產生。 |
| 觸發 | `ResearchWorkerService` 從佇列取出研究編號，呼叫 `ResearchOrchestrator.ExecuteAsync(id)`。 |
| 包含於 | UC01、UC07 |
| 前置條件 | 1. 該研究紀錄存在於資料庫。<br>2. LLM 已設定（未設定時走替代流程 2a）。 |
| 後置條件（成功） | `status = Completed` 或 `PartiallyCompleted`、`current_stage = Completed`、`progress_percentage = 100`，`report_markdown` 已寫入，所有來源已寫入 `research_sources` 並完成可信度與去重標記。 |
| 後置條件（失敗） | `status = Failed`，`error_message` 說明原因，**不產生虛假報告**。 |

**主要流程**

1. **分析主題（15%）**：Orchestrator 將狀態設為 Running、階段設為 AnalyzingTopic，呼叫 LLM 產生 `ResearchPlan`（精煉主題、研究目標、子問題、搜尋關鍵字、建議章節）。（FR02）
2. **蒐集資料（35% → 55%）**：Orchestrator 呼叫 `ResearchAgent.CollectAsync(plan)`；ResearchAgent 透過 6 個 `ISourceCollector` 蒐集來源，依網址去重，優先保留近 365 天的資料，近期來源少於 3 筆時才補充歷史資料。（FR04、FR08、FR09）
3. Orchestrator 將蒐集到的來源寫入 `research_sources`（可信度先標為 Unassessed），進度更新為 55%。（FR13）
4. **分析資料（60% → 80%）**：Orchestrator 呼叫 `AnalysisAgent.AnalyzeAsync()`；AnalysisAgent 以 `SourceDeduplicator` 辨識重複、以 `CredibilityEvaluator` 評估高／中／低可信度並以 LLM 校準，再由 LLM 產生執行摘要、最新發展、技術分析、技術比較與趨勢分析。（FR05、FR11、FR12、FR16–FR19）
5. Orchestrator 將可信度、重複標記與摘要寫回來源，進度更新為 80%。
6. **產生報告（85%）**：Orchestrator 呼叫 `ReportAgent.GenerateReportAsync()`；ReportAgent 排除重複與失敗來源、依可信度排序，請 LLM 依建議章節撰寫繁體中文報告，再由 `ReportMarkdownPostProcessor` 補上 H1 標題並以確定性的來源引用表取代 LLM 自行產生的參考資料。（FR06、FR13–FR15、NFR09）
7. **完成（100%）**：Orchestrator 儲存報告；若蒐集時沒有來源失敗，狀態設為 Completed，否則設為 PartiallyCompleted 並在 `error_message` 列出失敗來源。（FR07、FR10、FR23）

**替代流程**

- **1a／4a／6a. LLM 無法使用**（未設定或重試後仍失敗，拋出 `LlmUnavailableException`）：Orchestrator 將狀態設為 Failed、寫入錯誤訊息，流程結束。（SRS 第 9 節「AI API 無法使用」）
- **2a. 部分資料來源失敗**：ResearchAgent 繼續其他來源，回傳 `HasPartialFailures = true` 與失敗說明，主要流程照常繼續，第 7 步結果為 PartiallyCompleted。（FR10、NFR03）
- **2b. 完全沒有蒐集到來源**：Orchestrator 將狀態設為 Failed，訊息為「找不到足夠的 SAP 相關資料，系統不產生不實結論」，並附失敗來源說明，流程結束。
- **4b. LLM 將所有來源判為重複**：AnalysisAgent 至少保留品質最佳的一筆為有效來源。
- **6b. 沒有有效來源**：ReportAgent 仍產生安全報告，並加註資料限制聲明，不捏造內容。
- **任一步驟. 任務被取消**（應用程式關閉）：狀態設為 Failed，訊息為「研究任務已中斷，請重新啟動研究」。
- **任一步驟. 未預期例外**：狀態設為 Failed，訊息附例外說明。
- **應用程式重新啟動**：`ResearchWorkerService` 啟動時把所有仍為 Pending 或 Running 的紀錄標為 Failed，提示使用者重新研究（UC07）。

---

## UC03 查看研究進度

| 欄位 | 內容 |
| --- | --- |
| 主要參與者 | 使用者 |
| 目標 | 在研究執行期間看到目前階段與百分比。 |
| 觸發 | 使用者位於研究詳細頁或歷史紀錄頁，且有研究尚未結束。 |
| 前置條件 | 研究紀錄屬於目前的 `clientId`。 |
| 後置條件 | 頁面顯示最新的狀態、階段名稱與百分比；研究結束時停止輪詢。 |

**主要流程**

1. `research-progress.js` 以 `GET /Research/Status/{id}`（詳細頁）或 `GET /Research/Statuses?ids=...`（歷史頁批次）查詢進度，並附上 `X-Client-Id` Header。
2. 系統以 `clientId` 過濾後回傳 JSON：狀態、階段、百分比。
3. 頁面更新進度條、階段名稱（例如「蒐集相關資料」）與狀態標籤（等待中、執行中、已完成、部分完成、失敗）。
4. 狀態仍為 Pending 或 Running 時，腳本以退避間隔重複第 1–3 步。
5. 狀態變為 Completed、PartiallyCompleted 或 Failed 時停止輪詢並重新整理內容，接續 UC04。

**替代流程**

- **2a. 紀錄不存在或屬於其他瀏覽器**：回傳 404，頁面不顯示他人資料。
- **2b. 資料庫錯誤**：回傳 500 與 JSON 錯誤訊息，腳本稍後重試。

---

## UC04 查看研究報告與來源

| 欄位 | 內容 |
| --- | --- |
| 主要參與者 | 使用者 |
| 目標 | 閱讀完整研究報告，並追溯每個引用的原始來源。 |
| 前置條件 | 研究紀錄屬於目前的 `clientId`。 |
| 後置條件 | 頁面顯示安全渲染的報告與來源清單。 |

**主要流程**

1. 使用者開啟 `GET /Research/Detail/{id}`。
2. 系統以 `clientId` 讀取研究與其來源（`GetSessionDetailAsync`）。
3. 系統以 `MarkdownReportRenderer` 將報告 Markdown 轉為 HTML，移除 `<script>` 與 `javascript:` 連結，外部連結以新分頁開啟。
4. 頁面顯示報告章節、失敗或部分完成說明，以及來源清單（標題、網址、來源類型、發布日期、可信度高／中／低、是否重複）。
5. 使用者點選來源網址，開啟原始頁面。（FR13、AC08）

**替代流程**

- **2a. 紀錄不存在或屬於其他瀏覽器**：導向歷史紀錄頁並顯示「找不到編號 #id 的研究紀錄，可能已被刪除或屬於其他瀏覽器」。
- **2b. 資料庫錯誤**：導向歷史紀錄頁並顯示讀取失敗訊息。
- **4a. 研究尚未完成**：頁面顯示進度區塊，接續 UC03。

---

## UC05 匯出 PDF 報告

| 欄位 | 內容 |
| --- | --- |
| 主要參與者 | 使用者 |
| 目標 | 下載研究報告的 PDF 檔。 |
| 前置條件 | 1. 研究紀錄屬於目前的 `clientId`。<br>2. 研究已產生報告（`report_markdown` 不為空）。 |
| 後置條件（成功） | 瀏覽器下載一個 PDF 檔，檔名由主題產生並移除不合法字元。 |
| 後置條件（失敗） | 不下載檔案，原始報告完整保留。 |

**主要流程**

1. 使用者在詳細頁點選「匯出 PDF」（`GET /Research/ExportPdf/{id}`）。
2. 系統以 `clientId` 讀取研究詳情。
3. 系統以 `QuestPdfReportExporter` 產生含繁體中文字型、表格與來源清單的 PDF。
4. 系統回傳 `application/pdf` 檔案。

**替代流程**

- **2a. 紀錄不存在**：導向歷史紀錄頁並顯示「無法匯出 PDF」。
- **2b. 尚未產生報告**：導回詳細頁並顯示「尚未產生完整報告，無法匯出 PDF」。
- **3a. PDF 產生失敗**：導回詳細頁並顯示「PDF 報告匯出失敗，原始研究報告已完整保留」。（SRS 第 9 節）
- **2c. 資料庫錯誤**：導向歷史紀錄頁並顯示讀取失敗訊息。

---

## UC06 查看與搜尋歷史紀錄

| 欄位 | 內容 |
| --- | --- |
| 主要參與者 | 使用者 |
| 目標 | 找回自己先前做過的研究。 |
| 前置條件 | 無（沒有識別碼時視為沒有紀錄）。 |
| 後置條件 | 顯示屬於目前 `clientId` 的研究清單與總筆數。 |

**主要流程**

1. 使用者開啟 `GET /Research/History`，可選擇輸入關鍵字（`q`）或狀態篩選（`status`）。
2. 系統取得目前的 `clientId`。
3. 系統以 `client_id` 過濾，依建立時間新到舊查詢，套用關鍵字與狀態篩選（使用 `ix_research_sessions_client_id_created_at` 索引）。
4. 頁面列出每筆研究的主題、建立時間、狀態與進度；未結束的研究以 UC03 批次更新。
5. 使用者點選一筆研究，接續 UC04。

**替代流程**

- **2a. 沒有識別碼**：顯示空清單。
- **3a. 資料庫錯誤**：頁面顯示錯誤訊息，不拋出例外。

**業務規則**

- BR03：關閉瀏覽器後再開啟，只要 localStorage 中的 `clientId` 還在，就能取回紀錄（AC12）。換瀏覽器或裝置不保證同步（SRS 4.6）。

---

## UC07 重新執行研究

| 欄位 | 內容 |
| --- | --- |
| 主要參與者 | 使用者 |
| 目標 | 以同一主題再研究一次，例如先前失敗或想取得最新資料。 |
| 前置條件 | 原研究紀錄屬於目前的 `clientId`。 |
| 後置條件 | 建立一筆**新的** Pending 紀錄並排入佇列；原紀錄保持不變。 |

**主要流程**

1. 使用者在詳細頁點選「重新研究此主題」（`POST /Research/Retry/{id}`）。
2. 系統讀取原研究的主題。
3. 系統以相同主題執行 UC01 第 5–7 步（建立新紀錄、排入佇列、導向新紀錄的詳細頁）。
4. 系統執行 UC02（包含）。

**替代流程**

- **1a／2a. 沒有識別碼或紀錄不存在**：導向歷史紀錄頁並顯示「無法重新執行」。
- **3a. 資料庫錯誤**：導回原詳細頁並顯示「重新啟動研究任務失敗」。

---

## UC08 刪除或清除紀錄

| 欄位 | 內容 |
| --- | --- |
| 主要參與者 | 使用者 |
| 目標 | 刪除一筆研究，或清除自己所有的研究紀錄。 |
| 前置條件 | 位於歷史紀錄頁。 |
| 後置條件 | 被刪除的研究與其所有來源一併從資料庫移除（`ON DELETE CASCADE`）；其他瀏覽器的紀錄不受影響。 |

**主要流程（單筆刪除）**

1. 使用者在某筆研究點選刪除，系統開啟確認對話框。
2. 使用者確認（`POST /Research/Delete/{id}`）。
3. 系統只在紀錄屬於目前 `clientId` 時刪除。
4. 系統導回歷史紀錄頁並顯示「已成功刪除研究紀錄 #id」。

**替代流程（全部清除）**

- **1a.** 使用者點選「全部清除」，在確認對話框確認（`POST /Research/ClearAll`）；系統刪除目前 `clientId` 的所有紀錄並顯示刪除筆數。沒有紀錄時顯示「目前沒有可清除的歷史研究紀錄」。

**例外流程**

- **1b. 使用者在對話框取消**：不做任何變更。
- **3a. 紀錄不存在或屬於其他瀏覽器**：顯示「找不到編號 #id 的研究紀錄，無需刪除」。
- **3b. 資料庫錯誤**：顯示刪除失敗訊息。

---

## UC09 查看系統健康狀態

| 欄位 | 內容 |
| --- | --- |
| 主要參與者 | 使用者（或維運人員） |
| 目標 | 確認資料庫與 LLM 設定是否正常。 |
| 前置條件 | 無。 |
| 後置條件 | 顯示各項檢查的狀態。 |

**主要流程**

1. 使用者在網站導覽列開啟系統健康狀態對話框，或直接請求 `GET /health`。
2. 系統執行健康檢查：`postgresql`（`AddDbContextCheck`）與 LLM 設定檢查（`LlmConfigurationHealthCheck`）。
3. 系統回傳結構化 JSON，對話框顯示每項檢查的結果。

**替代流程**

- **2a. 資料庫無法連線**：該項顯示異常；首頁同時顯示資料庫未連線狀態，但網站不會因此崩潰。
- **2b. LLM 未設定**：該項顯示異常；此時啟動的研究會在 UC02 走替代流程 1a。
