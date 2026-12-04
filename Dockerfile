# Stage 1: Build & Publish
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY myFirstDotnetProject.csproj ./
RUN dotnet restore myFirstDotnetProject.csproj

COPY . ./
RUN dotnet publish myFirstDotnetProject.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# 安裝繁體中文字型（供 QuestPDF 匯出使用）與 curl（供容器健康檢查使用）
RUN apt-get update \
    && apt-get install -y --no-install-recommends fonts-noto-cjk fontconfig curl \
    && fc-cache -fv \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish ./

ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0 \
    Report__PdfFontFamily="Noto Sans CJK TC"

EXPOSE 8080
USER $APP_UID

HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
    CMD curl -fsS http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "myFirstDotnetProject.dll"]
