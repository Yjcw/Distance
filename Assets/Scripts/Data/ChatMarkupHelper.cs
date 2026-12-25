using System;
using System.Globalization;
using UnityEngine;

/// <summary>
/// 对话剧本内联演出标记解析器（纯文本/JSON 自由配置，零代码侵入）：
/// 支持在任意对方回复台词前/中写入犹豫输入标记：
///   - [[hesitate]]        ：默认 1 次写写删删（假输入 0.85s → 删掉停顿 0.55s → 真正输入）
///   - [[hesitate:2]]      ：连续 2 次写写删删（欲言又止感拉满）
///   - [[hesitate:1.2]]    ：1 次写写删删，自定义首次假输入 1.2 秒
///   - [[hesitate:2,0.9]]  ：2 次写写删删，每次假输入 0.9 秒
/// 可与 [[link:id]] 同时使用，渲染气泡与侧栏摘要时会自动隐藏该标记。
/// </summary>
public static class ChatMarkupHelper
{
    private const string HesitatePrefix = "[[hesitate";
    private const string TagSuffix = "]]";

    public const float DefaultHesitateTypingSeconds = 0.85f;
    public const float DefaultHesitateDeletePauseSeconds = 0.55f;

    /// <summary>提取 [[hesitate...]] 参数并返回剔除标记后的干净文本</summary>
    public static bool TryExtractHesitation(
        string rawText,
        out string strippedText,
        out int hesitateCount,
        out float hesitateDuration)
    {
        strippedText = rawText ?? string.Empty;
        hesitateCount = 0;
        hesitateDuration = DefaultHesitateTypingSeconds;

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
                        hesitateDuration = Mathf.Clamp(sec, 0.35f, 2.5f);
                    }
                }
                else if (parts.Length >= 2)
                {
                    if (int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cnt))
                        hesitateCount = Mathf.Clamp(cnt, 1, 4);
                    if (float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float sec))
                        hesitateDuration = Mathf.Clamp(sec, 0.35f, 2.5f);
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
}
