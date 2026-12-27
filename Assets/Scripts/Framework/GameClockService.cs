using System;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// 虚拟故事日历时钟服务（四处联动：聊天流时间戳 + 左侧列表时间 + 底部任务栏托盘时钟 + 外链相对时间）：
/// - 基于真实 DateTime 追踪故事日期与时间，跨过 23:59 → 00:00 时自动进位日期；
/// - 将外链/评论中的绝对时间戳（如 "2026-12-25 23:42 · 来自 桌面端"）按当前故事时刻实时换算为
///   “刚刚 / N 分钟前 / 今天 HH:mm / 昨晚 HH:mm / 昨天 HH:mm / 前天 HH:mm / N 天前 / M月d日 HH:mm”。
/// </summary>
public static class GameClockService
{
    private const float RealSecondsPerStoryMinute = 35f;
    private static readonly DateTime Epoch = new DateTime(2033, 1, 1, 0, 0, 0);
    private static readonly DateTime DefaultStartDateTime = new DateTime(2033, 5, 20, 21, 15, 0);

    // 匹配形如 "2026-12-25 23:42"、"2026/12/25 23:42"、"2026-12-23" 或 "{{time:2026-12-25 23:42}}"
    private static readonly Regex IsoDateTimeRegex = new Regex(
        @"(?:\{\{time:)?(?<y>\d{4})[-/](?<M>\d{1,2})[-/](?<d>\d{1,2})(?:[ T](?<h>\d{1,2}):(?<m>\d{2}))?(?:\}\})?",
        RegexOptions.Compiled);

    private static DateTime currentDateTime = DefaultStartDateTime;
    private static float secondAccumulator;

    public static event Action ClockChanged;

    public static DateTime CurrentDateTime => currentDateTime;
    public static int TotalMinutes => (int)(currentDateTime - Epoch).TotalMinutes;
    public static string CurrentDateText => currentDateTime.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
    public static string CurrentTimeText => currentDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Reset()
    {
        currentDateTime = DefaultStartDateTime;
        secondAccumulator = 0f;
        ClockChanged = null;
    }

    /// <summary>按章节配置设定故事起始日期与时刻（如 hhmm="23:18", dateText="2026/12/26"）</summary>
    public static void SetStoryClock(string hhmm, string dateText = null, bool forwardOnly = false)
    {
        int year = currentDateTime.Year;
        int month = currentDateTime.Month;
        int day = currentDateTime.Day;
        int hour = currentDateTime.Hour;
        int minute = currentDateTime.Minute;

        if (!string.IsNullOrWhiteSpace(dateText))
        {
            string[] dParts = dateText.Trim().Split(new[] { '/', '-' }, StringSplitOptions.RemoveEmptyEntries);
            if (dParts.Length == 3
                && int.TryParse(dParts[0], out int y)
                && int.TryParse(dParts[1], out int mo)
                && int.TryParse(dParts[2], out int da))
            {
                try
                {
                    DateTime parsed = new DateTime(Mathf.Clamp(y, 1970, 2999), Mathf.Clamp(mo, 1, 12), Mathf.Clamp(da, 1, DateTime.DaysInMonth(Mathf.Clamp(y, 1970, 2999), Mathf.Clamp(mo, 1, 12))));
                    year = parsed.Year;
                    month = parsed.Month;
                    day = parsed.Day;
                }
                catch { /* ignore malformed date */ }
            }
        }

        if (!string.IsNullOrWhiteSpace(hhmm))
        {
            string[] parts = hhmm.Trim().Split(':');
            if (parts.Length == 2
                && int.TryParse(parts[0], out int h)
                && int.TryParse(parts[1], out int m))
            {
                hour = Mathf.Clamp(h, 0, 23);
                minute = Mathf.Clamp(m, 0, 59);
            }
        }

        var target = new DateTime(year, month, day, hour, minute, 0);
        if (forwardOnly && target <= currentDateTime) return;
        currentDateTime = target;
        secondAccumulator = 0f;
        ClockChanged?.Invoke();
    }

    // 事件只配置钟点。比本章开场更早的钟点属于次日，不能用玩家当前时间判断跨日。
    public static void AdvanceStoryEvent(string date, string startTime, string eventTime)
    {
        if (string.IsNullOrWhiteSpace(eventTime)) return;
        if (!DateTime.TryParseExact(date + " " + eventTime, "yyyy/MM/dd HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var target)) return;
        if (DateTime.TryParseExact(date + " " + startTime, "yyyy/MM/dd HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) && target < start)
            target = target.AddDays(1);
        SetStoryClock(eventTime, target.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture), forwardOnly: true);
    }

    public static void ApplyDefaultForStageId(string stageId)
    {
        if (string.IsNullOrWhiteSpace(stageId)) return;
        string lower = stageId.ToLowerInvariant();
        if (lower.Contains("latenight") || lower.Contains("night") || lower.Contains("stage_02"))
            SetStoryClock("23:30");
        else if (lower.Contains("prologue") || lower.Contains("stage_01"))
            SetStoryClock("21:15");
    }

    public static void Tick(float unscaledDeltaTime)
    {
        if (unscaledDeltaTime <= 0f) return;
        secondAccumulator += unscaledDeltaTime;
        if (secondAccumulator >= RealSecondsPerStoryMinute)
        {
            int mins = Mathf.FloorToInt(secondAccumulator / RealSecondsPerStoryMinute);
            secondAccumulator -= mins * RealSecondsPerStoryMinute;
            AdvanceMinutes(mins);
        }
    }

    public static void AdvanceMinutes(int minutes)
    {
        if (minutes == 0) return;
        currentDateTime = currentDateTime.AddMinutes(minutes);
        ClockChanged?.Invoke();
    }

    public static void AdvanceDays(int days)
    {
        if (days == 0) return;
        currentDateTime = currentDateTime.AddDays(days);
        ClockChanged?.Invoke();
    }

    /// <summary>左侧会话列表右上角紧凑时间（仿微信 PC：当日 HH:mm → 昨天 → 前天 → MM/dd）</summary>
    public static string FormatSidebarTimestamp(DateTime eventTime)
    {
        int dayDiff = (currentDateTime.Date - eventTime.Date).Days;
        if (dayDiff == 0) return eventTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (dayDiff == 1) return "昨天";
        if (dayDiff == 2) return "前天";
        if (eventTime.Year == currentDateTime.Year) return eventTime.ToString("MM/dd", CultureInfo.InvariantCulture);
        return eventTime.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
    }

    /// <summary>聊天流居中时间戳（当日 HH:mm → 昨天 HH:mm → 前天 HH:mm → M月d日 HH:mm）</summary>
    public static string FormatChatBubbleTimestamp(DateTime eventTime)
    {
        int dayDiff = (currentDateTime.Date - eventTime.Date).Days;
        string hm = eventTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (dayDiff == 0) return hm;
        if (dayDiff == 1) return $"昨天 {hm}";
        if (dayDiff == 2) return $"前天 {hm}";
        if (eventTime.Year == currentDateTime.Year) return $"{eventTime.Month}月{eventTime.Day}日 {hm}";
        return $"{eventTime:yyyy/MM/dd} {hm}";
    }

    /// <summary>外链帖子与网友评论的拟真相对时间</summary>
    public static string FormatRelativeWebTime(DateTime eventTime, bool hasTimeOfDay)
    {
        int dayDiff = (currentDateTime.Date - eventTime.Date).Days;

        if (dayDiff == 0)
        {
            if (!hasTimeOfDay) return "今天";
            double minsAgo = (currentDateTime - eventTime).TotalMinutes;
            if (minsAgo >= -1 && minsAgo < 1) return "刚刚";
            if (minsAgo >= 1 && minsAgo < 60) return $"{(int)minsAgo} 分钟前";
            return $"今天 {eventTime:HH:mm}";
        }

        if (dayDiff == 1)
        {
            if (!hasTimeOfDay) return "昨天";
            string prefix = eventTime.Hour >= 19 ? "昨晚" : "昨天";
            return $"{prefix} {eventTime:HH:mm}";
        }

        if (dayDiff == 2)
            return hasTimeOfDay ? $"前天 {eventTime:HH:mm}" : "前天";

        if (dayDiff >= 3 && dayDiff <= 6 && !hasTimeOfDay)
            return $"{dayDiff} 天前";

        if (eventTime.Year == currentDateTime.Year)
            return hasTimeOfDay ? $"{eventTime.Month}月{eventTime.Day}日 {eventTime:HH:mm}" : $"{eventTime.Month}月{eventTime.Day}日";

        return hasTimeOfDay
            ? eventTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            : eventTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 自动扫描字符串中的绝对日期/时间戳（如 "2026-12-25 23:42 · 来自 桌面端"），
    /// 按当前故事时钟实时转换为相对中文时间；普通静态文案原样保留。
    /// </summary>
    public static string FormatDynamicTimeExpression(string rawText)
    {
        if (string.IsNullOrEmpty(rawText)) return string.Empty;

        return IsoDateTimeRegex.Replace(rawText, match =>
        {
            if (!int.TryParse(match.Groups["y"].Value, out int y)
                || !int.TryParse(match.Groups["M"].Value, out int mo)
                || !int.TryParse(match.Groups["d"].Value, out int da))
            {
                return match.Value;
            }

            bool hasHm = match.Groups["h"].Success && match.Groups["m"].Success;
            int h = 0, mi = 0;
            if (hasHm)
            {
                int.TryParse(match.Groups["h"].Value, out h);
                int.TryParse(match.Groups["m"].Value, out mi);
            }

            try
            {
                DateTime dt = new DateTime(y, mo, da, Mathf.Clamp(h, 0, 23), Mathf.Clamp(mi, 0, 59), 0);
                return FormatRelativeWebTime(dt, hasHm);
            }
            catch
            {
                return match.Value;
            }
        });
    }
}
