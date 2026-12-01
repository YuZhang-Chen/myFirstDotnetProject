namespace myFirstDotnetProject.Models.Enums;

public enum ResearchStatus
{
    Pending = 0,
    Running = 1,
    Completed = 2,
    PartiallyCompleted = 3,
    Failed = 4
}

public enum ResearchStage
{
    NotStarted = 0,
    AnalyzingTopic = 1,
    CollectingData = 2,
    AnalyzingData = 3,
    GeneratingReport = 4,
    Completed = 5
}

public enum DataSourceType
{
    SapOfficialWebsite = 1,
    SapOfficialDocs = 2,
    SapCommunity = 3,
    YouTube = 4,
    TechForum = 5,
    TechNews = 6,
    Other = 99
}

public enum CredibilityLevel
{
    Unassessed = 0,
    Low = 1,
    Medium = 2,
    High = 3
}

public enum SourceFetchStatus
{
    Succeeded = 1,
    Failed = 2
}

public static class ResearchEnumExtensions
{
    public static string ToDisplayName(this ResearchStatus status) => status switch
    {
        ResearchStatus.Pending => "等待中",
        ResearchStatus.Running => "執行中",
        ResearchStatus.Completed => "已完成",
        ResearchStatus.PartiallyCompleted => "部分完成",
        ResearchStatus.Failed => "失敗",
        _ => "未知"
    };

    public static string ToBadgeClass(this ResearchStatus status) => status switch
    {
        ResearchStatus.Pending => "bg-secondary",
        ResearchStatus.Running => "bg-primary",
        ResearchStatus.Completed => "bg-success",
        ResearchStatus.PartiallyCompleted => "bg-warning text-dark",
        ResearchStatus.Failed => "bg-danger",
        _ => "bg-secondary"
    };

    public static string ToDisplayName(this ResearchStage stage) => stage switch
    {
        ResearchStage.NotStarted => "尚未開始",
        ResearchStage.AnalyzingTopic => "分析研究主題",
        ResearchStage.CollectingData => "蒐集相關資料",
        ResearchStage.AnalyzingData => "分析及整理資料",
        ResearchStage.GeneratingReport => "產生研究報告",
        ResearchStage.Completed => "完成研究",
        _ => "未知"
    };

    public static string ToDisplayName(this DataSourceType sourceType) => sourceType switch
    {
        DataSourceType.SapOfficialWebsite => "SAP 官方網站",
        DataSourceType.SapOfficialDocs => "SAP 官方文件",
        DataSourceType.SapCommunity => "SAP Community",
        DataSourceType.YouTube => "YouTube",
        DataSourceType.TechForum => "技術論壇",
        DataSourceType.TechNews => "科技新聞網站",
        DataSourceType.Other => "其他來源",
        _ => "其他來源"
    };

    public static string ToDisplayName(this CredibilityLevel level) => level switch
    {
        CredibilityLevel.High => "高",
        CredibilityLevel.Medium => "中",
        CredibilityLevel.Low => "低",
        CredibilityLevel.Unassessed => "尚未評估",
        _ => "尚未評估"
    };

    public static string ToBadgeClass(this CredibilityLevel level) => level switch
    {
        CredibilityLevel.High => "bg-success",
        CredibilityLevel.Medium => "bg-warning text-dark",
        CredibilityLevel.Low => "bg-danger",
        _ => "bg-secondary"
    };

    public static string ToDisplayName(this SourceFetchStatus status) => status switch
    {
        SourceFetchStatus.Succeeded => "成功",
        SourceFetchStatus.Failed => "失敗",
        _ => "未知"
    };
}
