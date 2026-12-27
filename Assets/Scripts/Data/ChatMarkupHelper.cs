using System;
using System.Globalization;
using UnityEngine;

/// <summary>
/// 对话剧本内联演出标记解析器（纯文本/JSON 自由配置，零代码侵入）：
/// 1. 句前延迟标记（发送该句前先停顿指定秒数，再出现“对方正在输入…”）：
///   - [[delay:1.5]]           ：发送本句前等待 1.5 秒（范围 0~60 秒）
/// 2. 犹豫输入标记（底部三点气泡原地柔消停顿，零布局跳动）：
///   - [[hesitate]]            ：默认 1 次写写删删（三点气泡输入 1.30s → 原地柔消停顿 1.20s → 重新输入）
///   - [[hesitate:2]]          ：连续 2 次写写删删（欲言又止感拉满）
///   - [[hesitate:1.5]]        ：1 次写写删删，自定义首次假输入 1.5 秒
///   - [[hesitate:2,1.1]]      ：2 次写写删删，每次假输入 1.1 秒
///   - [[hesitate:2,1.1,1.3]]  ：2 次写写删删，每次假输入 1.1 秒、删字停顿 1.3 秒
/// 以上标记均可与 [[link:id]]、[[clue:id|文案]] 自由混搭，渲染气泡与侧栏摘要时会自动隐藏。
/// </summary>
public static class ChatMarkupHelper
{
    public struct FocusDirective
    {
        public bool HasFocus;
        public bool IsClear;
        public string TargetKey;
        public string Caption;
        public bool LockOutside;
    }

    // 剧本和真心牌的内部通知，不作为会话双方说出口的台词。
    public const string SystemPrefix = "[[system]]";

    public static bool TryExtractSystem(string text, out string body)
    {
        bool system = text != null && text.StartsWith(SystemPrefix, StringComparison.Ordinal);
        body = system ? text.Substring(SystemPrefix.Length).TrimStart() : text;
        return system;
    }

    private const string HesitatePrefix = "[[hesitate";
    private const string DelayPrefix = "[[delay:";
    private const string FocusPrefix = "[[focus:";
    private const string TagSuffix = "]]";

    public const float DefaultHesitateTypingSeconds = 1.30f;
    public const float DefaultHesitateDeletePauseSeconds = 1.20f;
    public const float MaxCustomDelaySeconds = 60f;

    /// <summary>提取 [[focus:目标|提示文字|lock]] 或 [[focus:clear]] 界面高亮标记并返回剔除后的文本</summary>
    public static bool TryExtractFocus(string rawText, out string strippedText, out FocusDirective directive)
    {
        strippedText = rawText ?? string.Empty;
        directive = default;
        if (string.IsNullOrEmpty(rawText)) return false;

        int start = rawText.IndexOf(FocusPrefix, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return false;

        int end = rawText.IndexOf(TagSuffix, start + FocusPrefix.Length, StringComparison.Ordinal);
        if (end < 0) return false;

        string inner = rawText.Substring(start + FocusPrefix.Length, end - (start + FocusPrefix.Length)).Trim();
        string[] parts = inner.Split('|');
        string target = parts.Length > 0 ? parts[0].Trim() : string.Empty;

        directive.HasFocus = true;
        if (string.IsNullOrEmpty(target) ||
            string.Equals(target, "clear", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(target, "none", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(target, "off", StringComparison.OrdinalIgnoreCase))
        {
            directive.IsClear = true;
        }
        else
        {
            directive.TargetKey = target;
            if (parts.Length >= 2)
            {
                string p1 = parts[1].Trim();
                if (IsLockFlag(p1) && parts.Length == 2)
                    directive.LockOutside = true;
                else
                    directive.Caption = p1;
            }
            if (parts.Length >= 3 && IsLockFlag(parts[2].Trim()))
                directive.LockOutside = true;
        }

        string before = rawText.Substring(0, start);
        string after = rawText.Substring(end + TagSuffix.Length);
        strippedText = (before + after).TrimStart();
        return true;
    }

    private static bool IsLockFlag(string token)
    {
        return string.Equals(token, "lock", StringComparison.OrdinalIgnoreCase)
            || string.Equals(token, "mask", StringComparison.OrdinalIgnoreCase)
            || string.Equals(token, "true", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>提取 [[delay:秒数]] 标记并返回剔除该标记后的文本（未配置时返回 false）</summary>
    public static bool TryExtractDelay(string rawText, out string strippedText, out float delaySeconds)
    {
        strippedText = rawText ?? string.Empty;
        delaySeconds = 0f;
        if (string.IsNullOrEmpty(rawText)) return false;

        int start = rawText.IndexOf(DelayPrefix, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return false;

        int end = rawText.IndexOf(TagSuffix, start + DelayPrefix.Length, StringComparison.Ordinal);
        if (end < 0) return false;

        string arg = rawText.Substring(start + DelayPrefix.Length, end - (start + DelayPrefix.Length)).Trim();
        if (float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out float sec))
            delaySeconds = Mathf.Clamp(sec, 0f, MaxCustomDelaySeconds);

        string before = rawText.Substring(0, start);
        string after = rawText.Substring(end + TagSuffix.Length);
        strippedText = (before + after).TrimStart();
        return true;
    }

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

    /// <summary>快速剔除 [[delay:...]]、[[focus:...]] 与 [[hesitate...]] 演出标记用于界面展示</summary>
    public static string StripHesitationTag(string rawText)
    {
        TryExtractDelay(rawText, out string noDelay, out _);
        TryExtractSystem(noDelay, out string body);
        TryExtractFocus(body, out string noFocus, out _);
        TryExtractHesitation(noFocus, out string stripped, out _, out _);
        return stripped;
    }

    /// <summary>剔除 [[delay:...]]、[[hesitate...]] 与 [[clue:id|文案]] 标记，返回用于侧栏摘要或字数统计的纯文本</summary>
    public static string StripInlineMarkupForPlainText(string rawText)
    {
        string noPerf = StripHesitationTag(rawText);
        return ContextClueRegistry.StripClueMarkup(noPerf);
    }
}
