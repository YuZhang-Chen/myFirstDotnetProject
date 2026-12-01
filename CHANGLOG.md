# Change Log

All notable changes to this project will be documented in this file.

The format is based on Keep a Changelog and this project adheres to Semantic Versioning.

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
