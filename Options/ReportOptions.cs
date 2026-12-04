namespace myFirstDotnetProject.Options;

public class ReportOptions
{
    public const string SectionName = "Report";

    /// <summary>
    /// Report Agent 生成研究報告時採用的 LLM Temperature。
    /// </summary>
    public float Temperature { get; set; } = 0.35f;

    /// <summary>
    /// Report Agent 生成完整研究報告之最大輸出 Token 數。
    /// </summary>
    public int MaxOutputTokens { get; set; } = 6144;

    /// <summary>
    /// 傳入 Report Agent Prompt 的有效來源上限數。
    /// </summary>
    public int MaxSourcesInPrompt { get; set; } = 15;

    /// <summary>
    /// 是否由確定性後處理器統一產生「資料來源引用」章節，確保網址與日期 100% 可追溯且無幻覺。
    /// </summary>
    public bool AppendDeterministicReferencesSection { get; set; } = true;

    /// <summary>
    /// PDF 匯出主要字體名稱（Windows 內建微軟正黑體，支援繁體中文與英文技術術語）。
    /// </summary>
    public string PdfFontFamily { get; set; } = "Microsoft JhengHei";

    /// <summary>
    /// PDF 匯出備援字體清單。
    /// </summary>
    public List<string> PdfFallbackFontFamilies { get; set; } = ["Noto Sans CJK TC", "Noto Sans TC", "Segoe UI"];

    /// <summary>
    /// 選填：自訂字體檔案路徑（.ttf / .otf），供 Linux 或 Docker 容器環境載入中文字體使用。
    /// </summary>
    public string PdfFontPath { get; set; } = string.Empty;
}
