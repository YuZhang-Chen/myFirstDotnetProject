# SAP Intelligence Hub — 系統設計說明（UML / ER）

- **對應版本**：`v1.0.0`
- **更新日期**：2026-12-04
- **需求依據**：[PLAN.md](../PLAN.md)（SRS v1.0）
- **圖表格式**：PNG 圖檔（`docs/images/uml/`，與線上設計文件相同樣式）；每張圖下方附 Mermaid 文字版，展開即可檢視與編輯

SAP Intelligence Hub 是一套 ASP.NET Core MVC（.NET 10）網站：使用者輸入 SAP 研究主題，背景的 Orchestrator 依序驅動三個 Agent，產出附來源引用的繁體中文研究報告，並可匯出 PDF。

本文件以系統架構圖、ER 模型與 UML 視圖說明 `v1.0.0` 的實作結構，內容取自原始碼，不含尚未實作的設計。

| 項目 | 實作 |
| --- | --- |
| 展示層 | Razor Views、`research-progress.js` 輪詢進度 |
| 控制器 | `HomeController`、`ResearchController` |
| 背景執行 | `ResearchTaskQueue`（`Channel<int>`）+ `ResearchWorkerService`（`BackgroundService`） |
| 協調與 Agent | `ResearchOrchestrator` → `ResearchAgent`、`AnalysisAgent`、`ReportAgent` |
| AI | `ILlmClientService`（Microsoft.Extensions.AI；Gemini、Azure OpenAI、OpenAI、vLLM、OpenRouter） |
| 資料來源 | 6 個 `ISourceCollector`：SAP Help Portal、SAP RSS、Stack Overflow、Google News RSS、YouTube、Tavily Web Search |
| 持久化 | EF Core + PostgreSQL 17（`research_sessions`、`research_sources`） |
| 報告輸出 | Markdown 後處理、安全 HTML 渲染、QuestPDF 匯出 |
| 匿名身分 | localStorage 識別碼，經 `X-Client-Id` Header 或 Cookie 傳給伺服器 |

## 目錄

1. [使用案例圖](#1-使用案例圖)
2. [系統架構圖](#2-系統架構圖)
3. [ER 模型](#3-er-模型)
4. [類別圖（Agent 介面與資料契約）](#4-類別圖agent-介面與資料契約)
5. [循序圖](#5-循序圖)
6. [狀態圖](#6-狀態圖)
7. [部署圖](#7-部署圖)

---

## 1. 使用案例圖

![使用案例圖](./images/uml/01-use-case.png)

<details>
<summary>Mermaid 文字版（可編輯）</summary>

Mermaid 沒有原生使用案例圖，文字版以 flowchart 表示：圓角框為使用案例，虛線為 «include»。

```mermaid
flowchart LR
    User(["👤 使用者<br/>（匿名瀏覽器）"])
    LLM["«外部系統»<br/>LLM 服務"]
    Src["«外部系統»<br/>外部資料來源"]

    subgraph Hub["SAP Intelligence Hub"]
        UC1(["輸入主題並啟動研究"])
        UC2(["查看研究進度"])
        UC3(["查看研究報告與來源"])
        UC4(["匯出 PDF 報告"])
        UC5(["查看與搜尋歷史紀錄"])
        UC6(["重新執行研究"])
        UC7(["刪除或清除紀錄"])
        UC8(["查看系統健康狀態"])
        RUN(["執行 Multi-Agent 研究"])
    end

    User --- UC1 & UC2 & UC3 & UC4 & UC5 & UC6 & UC7 & UC8
    UC1 -. "«include»" .-> RUN
    UC6 -. "«include»" .-> RUN
    RUN --- LLM
    RUN --- Src
```

</details>

使用者不需登入，以瀏覽器的匿名識別碼區分紀錄（UR01、FR26）。「啟動研究」與「重新執行研究」都包含「執行 Multi-Agent 研究」，後者在背景呼叫 LLM 服務與外部資料來源，使用者只透過進度頁觀察結果。

各使用案例的前置條件、主要流程與替代流程見 [USE_CASES.md](./USE_CASES.md)；需求、程式碼與測試的對照見 [TRACEABILITY.md](./TRACEABILITY.md)。

---

## 2. 系統架構圖

![系統架構圖](./images/uml/02-architecture.png)

<details>
<summary>Mermaid 文字版（可編輯）</summary>

```mermaid
flowchart TB
    Browser["<b>用戶端：瀏覽器</b><br/>Razor 頁面 · client-identity.js · research-progress.js"]

    subgraph App["Web 應用：ASP.NET Core MVC（.NET 10）· Docker 容器"]
        direction TB
        subgraph Sync["同步請求"]
            Ctrl["Controllers<br/>HomeController、ResearchController"]
            Svc["應用服務<br/>ResearchHistoryService：紀錄 CRUD<br/>ClientIdentityService：匿名身分<br/>報告渲染 HTML、QuestPDF 匯出"]
        end
        subgraph Bg["背景研究管線"]
            Queue["TaskQueue<br/>Channel&lt;int&gt;"]
            Worker["WorkerService<br/>BackgroundService"]
            Orch["Orchestrator<br/>規劃主題、更新進度"]
            RA["ResearchAgent<br/>蒐集 6 類來源"]
            AA["AnalysisAgent<br/>去重、可信度、分析"]
            RP["ReportAgent<br/>撰寫、後處理報告"]
        end
    end

    DB[("PostgreSQL 17<br/>research_sessions<br/>research_sources")]
    Sources["外部資料來源<br/>SAP Help Portal、SAP RSS、Stack Overflow、<br/>Google News、YouTube、Tavily"]
    LLMAPI["LLM API<br/>Gemini、Azure OpenAI、OpenAI、vLLM、OpenRouter"]

    Browser -- "HTTP：表單送出、Status 輪詢" --> Ctrl
    Ctrl --> Svc
    Ctrl -- "Enqueue" --> Queue
    Queue --> Worker --> Orch
    Orch -- "②" --> RA
    Orch -- "③" --> AA
    Orch -- "④" --> RP
    Svc -- "EF Core" --> DB
    Orch -- "EF Core：更新進度" --> DB
    RA -- "HTTP / RSS / API" --> Sources
    Orch -- "① 主題規劃" --> LLMAPI
    AA -- "Prompt / JSON" --> LLMAPI
    RP -- "Prompt / JSON" --> LLMAPI

    classDef core fill:#e7f1fb,stroke:#2f6fd6,stroke-width:2px;
    class Orch core;
```

</details>

Web 應用內分成兩條路徑：同步請求中，Controller 只建立紀錄並把編號排入 TaskQueue；背景管線中，WorkerService 取出任務後由 Orchestrator 依序驅動三個 Agent（②–④，① 是 Orchestrator 自己的主題規劃）。所有元件都以介面注入，更換 LLM 提供者或新增資料來源不必改動上層（NFR05）。

---

## 3. ER 模型

![ER 模型](./images/uml/03-er-model.png)

<details>
<summary>Mermaid 文字版（可編輯）</summary>

```mermaid
erDiagram
    research_sessions ||--o{ research_sources : "ON DELETE CASCADE"

    research_sessions {
        integer id PK "NN"
        varchar(128) client_id "NN"
        varchar(300) topic "NN"
        integer status "NN, 預設 0"
        integer current_stage "NN, 預設 0"
        integer progress_percentage "NN, 預設 0, 0-100"
        text report_markdown
        varchar(1000) error_message
        timestamptz created_at "NN"
        timestamptz completed_at
    }

    research_sources {
        integer id PK "NN"
        integer research_session_id FK "NN"
        integer source_type "NN"
        varchar(500) title "NN"
        varchar(2048) url "NN"
        timestamptz published_at
        integer fetch_status "NN"
        integer credibility "NN, 預設 0"
        boolean is_duplicate "NN, 預設 false"
        text summary
    }
```

</details>

資料庫只有兩張表：一次研究一筆 `research_sessions`，其下以外鍵 `research_session_id` 保存所有蒐集到的 `research_sources`，刪除研究時以 `ON DELETE CASCADE` 一併刪除。`client_id` 是匿名識別碼，每個查詢都以它過濾，實現瀏覽器之間的紀錄隔離。

| 約束／索引 | 表 | 內容 |
| --- | --- | --- |
| `ck_research_sessions_progress_range` | research_sessions | `progress_percentage` 介於 0–100 |
| `ix_research_sessions_created_at` | research_sessions | `created_at` 遞減 |
| `ix_research_sessions_client_id_created_at` | research_sessions | `client_id`、`created_at` 遞減，供歷史紀錄查詢 |
| `ix_research_sources_research_session_id` | research_sources | `research_session_id` |

狀態與分類欄位（`status`、`current_stage`、`source_type`、`fetch_status`、`credibility`）以 integer 儲存 C# 列舉值：

| 欄位 | C# 列舉 | 值 |
| --- | --- | --- |
| `status` | `ResearchStatus` | 0 Pending、1 Running、2 Completed、3 PartiallyCompleted、4 Failed |
| `current_stage` | `ResearchStage` | 0 NotStarted、1 AnalyzingTopic、2 CollectingData、3 AnalyzingData、4 GeneratingReport、5 Completed |
| `source_type` | `DataSourceType` | 1 SapOfficialWebsite、2 SapOfficialDocs、3 SapCommunity、4 YouTube、5 TechForum、6 TechNews、99 Other |
| `credibility` | `CredibilityLevel` | 0 Unassessed、1 Low、2 Medium、3 High |
| `fetch_status` | `SourceFetchStatus` | 1 Succeeded、2 Failed |

---

## 4. 類別圖（Agent 介面與資料契約）

![類別圖：Agent 介面與資料契約](./images/uml/04-class-agents.png)

<details>
<summary>Mermaid 文字版（可編輯）</summary>

```mermaid
classDiagram
    direction TB

    class IResearchOrchestrator {
        <<interface>>
        +ExecuteAsync(sessionId int) Task
    }
    class ResearchOrchestrator {
        +ExecuteAsync(sessionId int) Task
        -PlanTopicAsync(topic string) ResearchPlan
    }
    class IResearchAgent {
        <<interface>>
        +CollectAsync(plan) ResearchCollectionResult
    }
    class IAnalysisAgent {
        <<interface>>
        +AnalyzeAsync(plan, collection) AnalysisResult
    }
    class IReportAgent {
        <<interface>>
        +GenerateReportAsync(plan, analysis) ReportResult
    }
    class ResearchAgent {
        -ISourceCollector[] collectors
        -ResearchDataSourcesOptions options
    }
    class AnalysisAgent {
        -ILlmClientService llmClient
        -ICredibilityEvaluator credibilityEvaluator
        -ISourceDeduplicator sourceDeduplicator
    }
    class ReportAgent {
        -ILlmClientService llmClient
        -IReportMarkdownPostProcessor postProcessor
    }

    class ResearchPlan {
        <<record>>
        +string NormalizedTopic
        +string[] SubQuestions
        +string[] SearchKeywords
        +string[] RecommendedSections
    }
    class ResearchCollectionResult {
        <<record>>
        +CollectedSourceDraft[] Sources
        +string[] FailedSourceNotes
        +bool HasPartialFailures
    }
    class AnalysisResult {
        <<record>>
        +AnalyzedSourceItem[] AnalyzedSources
        +string ExecutiveSummary
        +string TechnicalAnalysis
        +string TrendAnalysis
    }
    class ReportResult {
        <<record>>
        +string ReportMarkdown
        +string[] SectionTitles
    }

    IResearchOrchestrator <|.. ResearchOrchestrator
    ResearchOrchestrator --> IResearchAgent
    ResearchOrchestrator --> IAnalysisAgent
    ResearchOrchestrator --> IReportAgent
    IResearchAgent <|.. ResearchAgent
    IAnalysisAgent <|.. AnalysisAgent
    IReportAgent <|.. ReportAgent

    ResearchPlan ..> ResearchCollectionResult : 蒐集
    ResearchCollectionResult ..> AnalysisResult : 分析
    AnalysisResult ..> ReportResult : 產生報告
```

</details>

三個 Agent 彼此不直接呼叫，只由 `ResearchOrchestrator` 依序串接；每個階段的輸出 record 是下一個階段的輸入。

圖中的 record 只列主要屬性，完整欄位見 `Agents/Models/AgentContracts.cs`：`ResearchPlan` 另有 `OriginalTopic`、`ResearchObjective`；`AnalysisResult` 另有 `KeyFindings`、`TechnicalComparison`（FR18）與 `RecentDevelopments`（FR16）。`ResearchAgent` 不使用 LLM，只有主題規劃、`AnalysisAgent` 與 `ReportAgent` 會呼叫 `ILlmClientService`。

---

## 5. 循序圖

![循序圖：建立研究到報告完成](./images/uml/05-sequence.png)

<details>
<summary>Mermaid 文字版（可編輯）</summary>

```mermaid
sequenceDiagram
    autonumber
    actor B as 瀏覽器
    participant C as ResearchController
    participant Q as ResearchTaskQueue
    participant W as ResearchWorkerService
    participant O as ResearchOrchestrator
    participant RA as ResearchAgent
    participant AA as AnalysisAgent
    participant RP as ReportAgent
    participant L as LLM

    B->>C: POST /Research/Create
    C->>C: CreateSessionAsync（Pending 寫入 DB）
    C->>Q: EnqueueAsync(id)
    C-->>B: 302 → Detail

    W->>Q: DequeueAsync()
    Q-->>W: sessionId
    W->>O: ExecuteAsync(id)

    Note over O: ① 分析主題 15%
    O->>L: 規劃研究計畫（JSON）
    L-->>O: ResearchPlan

    Note over O: ② 蒐集資料 35% → 55%
    O->>RA: CollectAsync(plan)
    RA->>RA: 6 個 ISourceCollector 蒐集
    RA-->>O: ResearchCollectionResult

    Note over O: ③ 分析資料 60% → 80%
    O->>AA: AnalyzeAsync(plan, collection)
    AA->>L: 摘要與分析
    L-->>AA: JSON 結果
    AA-->>O: AnalysisResult

    Note over O: ④ 產生報告 85%
    O->>RP: GenerateReportAsync(plan, analysis)
    RP->>L: 撰寫報告
    L-->>RP: Markdown
    RP-->>O: ReportResult

    Note over O: ⑤ 完成 100%
    O->>O: 儲存報告，Status = Completed / PartiallyCompleted

    loop 狀態尚未結束
        B->>C: GET /Research/Status/{id}
        C-->>B: 階段、百分比、狀態
    end
```

</details>

Controller 只負責建立紀錄與排入佇列，立即導向詳細頁；瀏覽器之後以 `research-progress.js` 輪詢 Status，直到狀態變成已完成、部分完成或失敗。蒐集不到任何來源、LLM 無法使用或發生例外時，Orchestrator 改呼叫 `MarkFailedAsync`，流程在該處結束。

---

## 6. 狀態圖

![狀態圖：ResearchStatus 與 ResearchStage](./images/uml/06-state.png)

<details>
<summary>Mermaid 文字版（可編輯）</summary>

```mermaid
stateDiagram-v2
    [*] --> Pending : 建立（Create / Retry）
    Pending --> Running : Worker 取出任務
    Pending --> Failed : 系統重啟復原

    state Running {
        [*] --> AnalyzingTopic
        AnalyzingTopic --> CollectingData : 15% → 35%
        CollectingData --> AnalyzingData : 55% → 60%
        AnalyzingData --> GeneratingReport : 80% → 85%
    }

    Running --> Completed : 全部來源成功（100%）
    Running --> PartiallyCompleted : HasPartialFailures（100%）
    Running --> Failed : 無來源、LLM 不可用、例外或中斷

    Completed --> [*]
    PartiallyCompleted --> [*]
    Failed --> [*]

    note right of Failed
        寫入 ErrorMessage；
        重新執行會建立新的 Pending 紀錄，原紀錄不變
    end note
```

</details>

外層狀態對應 `ResearchStatus`，Running 內的子狀態對應 `ResearchStage`（FR21–FR23）。Running 中的任何階段失敗都會直接轉為 Failed；應用程式重啟時，`ResearchWorkerService` 會把所有仍是 Pending 或 Running 的紀錄標為 Failed。

---

## 7. 部署圖

![部署圖：docker compose](./images/uml/07-deployment.png)

<details>
<summary>Mermaid 文字版（可編輯）</summary>

```mermaid
flowchart LR
    Browser["«device»<br/><b>使用者瀏覽器</b><br/>Razor 頁面 + JS<br/>localStorage：clientId"]

    subgraph Host["«Docker host» docker-compose.yml"]
        Web["«container»<br/><b>sap-intelligence-hub-web</b><br/>ASP.NET Core（.NET 10）<br/>埠 8080，啟動時套用 Migration<br/>volume：dataprotection_keys"]
        PG[("«container»<br/><b>sap-intelligence-hub-db</b><br/>postgres:17-alpine<br/>127.0.0.1:5432，healthcheck<br/>volume：postgres_data")]
        Admin["«container»<br/><b>pgAdmin 4</b><br/>127.0.0.1:5050<br/>volume：pgadmin_data"]
    end

    LLMAPI["«外部服務»<br/><b>LLM API</b><br/>Gemini、Azure OpenAI、<br/>OpenAI、vLLM、OpenRouter"]
    Sources["«外部服務»<br/><b>資料來源 API</b><br/>Tavily、YouTube Data API v3<br/>SAP Help、RSS、Stack Overflow"]

    Browser -- "HTTP :8080" --> Web
    Web -- "TCP 5432" --> PG
    Admin -- "管理" --> PG
    Web -- "HTTPS" --> LLMAPI
    Web -- "HTTPS" --> Sources
```

</details>

PostgreSQL 與 pgAdmin 只綁定 `127.0.0.1`，外部只能連到 Web 容器的 8080 埠；Web 容器等 PostgreSQL healthcheck 通過才啟動。LLM 與資料來源的金鑰由 `.env` 注入，不進入映像檔。
