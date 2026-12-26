using System;
using System.Globalization;
using UnityEngine;

/// <summary>
/// 对话剧本内联演出标记解析器（纯文本/JSON 自由配置，零代码侵入）：
/// 支持在任意对方回复台词前/中写入犹豫输入标记（底部三点气泡原地柔消停顿，零布局跳动）：
///   - [[hesitate]]            ：默认 1 次写写删删（三点气泡输入 1.30s → 原地柔消停顿 1.20s → 重新输入）
///   - [[hesitate:2]]          ：连续 2 次写写删删（欲言又止感拉满）
///   - [[hesitate:1.5]]        ：1 次写写删删，自定义首次假输入 1.5 秒
///   - [[hesitate:2,1.1]]      ：2 次写写删删，每次假输入 1.1 秒
///   - [[hesitate:2,1.1,1.3]]  ：2 次写写删删，每次假输入 1.1 秒、删字停顿 1.3 秒
/// 可与 [[link:id]] 同时使用，渲染气泡与侧栏摘要时会自动隐藏该标记。
/// </summary>
public static class ChatMarkupHelper
{
    private const string HesitatePrefix = "[[hesitate";
    private const string TagSuffix = "]]";

    public const float DefaultHesitateTypingSeconds = 1.30f;
    public const float DefaultHesitateDeletePauseSeconds = 1.20f;

    /// <summary>提取 [[hesitate...]] 参数并返回剔除标记后的干净文本</summary>
    public static bool TryExtractHesitation(
        string rawText,
        out string strippedText,
        out int hesitateCount,
        out float hesitateDuration)
    {
        return TryExtractHesitation(rawText, out strippedText, out hesitateCount, out hesitateDuration, out _);
    }

    /// <summary>提取 [[hesitate...]] 完整参数（含可选自定义删字停顿时长，未指定时为 -1）</summary>
    public static bool TryExtractHesitation(
        string rawText,
        out string strippedText,
        out int hesitateCount,
        out float hesitateDuration,
        out float customPauseSeconds)
    {
        strippedText = rawText ?? string.Empty;
        hesitateCount = 0;
        hesitateDuration = DefaultHesitateTypingSeconds;
        customPauseSeconds = -1f;

        if (string.IsNullOrEmpty(rawText)) return false;

        int start = rawText.IndexOf(HesitatePrefix, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return false;

        int end = rawText.IndexOf(TagSuffix, start + HesitatePrefix.Length, StringComparison.Ordinal);
        if (end < 0) return false;

        string inner = rawText.Substring(start + HesitatePrefix.Length, end - (start + HesitatePrefix.Length)).Trim();
        hesitateCount = 1;
        hesitateDuration = DefaultHesitateTypingSeconds;

        if (inner.StartsWith(":"))
        {
            string arg = inner.Substring(1).Trim();
            if (!string.IsNullOrEmpty(arg))
            {
                string[] parts = arg.Split(',');
                if (parts.Length == 1)
                {
                    if (int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cnt) && cnt >= 1 && cnt <= 4 && !parts[0].Contains("."))
                    {
                        hesitateCount = cnt;
                    }
                    else if (float.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float sec))
                    {
                        hesitateCount = 1;
                        hesitateDuration = Mathf.Clamp(sec, 0.45f, 3.0f);
                    }
                }
                else if (parts.Length >= 2)
                {
                    if (int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cnt))
                        hesitateCount = Mathf.Clamp(cnt, 1, 4);
                    if (float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float sec))
                        hesitateDuration = Mathf.Clamp(sec, 0.45f, 3.0f);
                    if (parts.Length >= 3 && float.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float pause))
                        customPauseSeconds = Mathf.Clamp(pause, 0.45f, 3.0f);
                }
            }
        }

        string before = rawText.Substring(0, start);
        string after = rawText.Substring(end + TagSuffix.Length);
        strippedText = (before + after).TrimStart();
        return true;
    }

    /// <summary>快速剔除 [[hesitate...]] 标记用于界面展示</summary>
    public static string StripHesitationTag(string rawText)
    {
        TryExtractHesitation(rawText, out string stripped, out _, out _);
        return stripped;
    }

    /// <summary>剔除 [[hesitate...]] 与 [[clue:id|文案]] 标记，返回用于侧栏摘要或字数统计的纯文本</summary>
    public static string StripInlineMarkupForPlainText(string rawText)
    {
        string noHesitate = StripHesitationTag(rawText);
        return ContextClueRegistry.StripClueMarkup(noHesitate);
    }
}
