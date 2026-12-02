namespace myFirstDotnetProject.Options;

public class AnalysisOptions
{
    public const string SectionName = "Analysis";

    /// <summary>
    /// 標題正規化後之 Jaccard 相似度門檻（達標即判定為重複來源）。
    /// </summary>
    public double TitleSimilarityThreshold { get; set; } = 0.78;

    /// <summary>
    /// 標題與摘要複合比對時之標題相似度門檻。
    /// </summary>
    public double CombinedTitleSimilarityThreshold { get; set; } = 0.50;

    /// <summary>
    /// 標題與摘要複合比對時之摘要相似度門檻。
    /// </summary>
    public double CombinedSnippetSimilarityThreshold { get; set; } = 0.60;

    /// <summary>
    /// 視為「近期資料」並給予可信度時效加分之天數視窗。
    /// </summary>
    public int RecentDaysForCredibilityBoost { get; set; } = 365;

    /// <summary>
    /// Stage A 單批送交 LLM 評估與摘要之最大來源數，避免單次輸出過長截斷。
    /// </summary>
    public int SourceAssessmentBatchSize { get; set; } = 10;

    /// <summary>
    /// Stage B 深度分析最多納入之非重複有效來源數。
    /// </summary>
    public int MaxSourcesForDeepAnalysis { get; set; } = 15;

    /// <summary>
    /// 傳送給 LLM 之單筆原始摘要最大字元數。
    /// </summary>
    public int MaxSnippetCharsForPrompt { get; set; } = 600;

    /// <summary>
    /// 是否允許 Stage A 透過 LLM 補充跨語言或改寫型之語意重複判定。
    /// </summary>
    public bool EnableLlmSemanticDeduplication { get; set; } = true;
}
