# Change Log

All notable changes to this project will be documented in this file.

The format is based on Keep a Changelog and this project adheres to Semantic Versioning.

### Phase 1 - 建立 ASP.NET Core MVC 專案及 Docker PostgreSQL
- 新增 `docker-compose.yml` 與 `.env.example`，建置具持久化 Volume 與健康檢查的 PostgreSQL 17 容器
- 安裝 EF Core / Npgsql 10 套件（`Npgsql.EntityFrameworkCore.PostgreSQL`、`Microsoft.EntityFrameworkCore.Design`、`Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`）
- 建立 `Data/AppDbContext.cs`、模組化專案目錄骨架（`Services`、`Orchestrator`、`Agents`、`ViewModels`）與 `/health` 健康檢查端點
- 更新 `HomeController` 與 Razor Views 為 SAP Intelligence Hub 繁體中文首頁骨架（含 PostgreSQL 連線狀態顯示）
- 更新 `.gitignore` 與 `README.md` 開發環境啟動說明
