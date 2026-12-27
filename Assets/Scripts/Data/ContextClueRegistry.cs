using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

[Serializable]
public class ClueInterpretationEntry
{
    public string id;
    public string stanceName;
    public string color = "Warm";
    public string summary;
    public int contextTurnCost = 1;
    public string battleRuleType;
    public int ruleValue;
    public string ruleBadgeName;
    public string ruleDescription;
    public int initialBarrierReduction;
    public int bonusStability;
    public int initialDistanceShift;
    public string unlockMessageId;
    public string battleOpeningNote;
    public string emitFlag;

    public string DisplayStanceName => !string.IsNullOrWhiteSpace(stanceName) ? stanceName.Trim() : id;

    public CardColor GetCardColor()
    {
        if (!string.IsNullOrWhiteSpace(color) && Enum.TryParse(color.Trim(), true, out CardColor parsed))
            return parsed;
        return CardColor.Warm;
    }

    public ClueBattleRuleType GetBattleRuleType()
    {
        if (!string.IsNullOrWhiteSpace(battleRuleType) && Enum.TryParse(battleRuleType.Trim(), true, out ClueBattleRuleType parsed))
            return parsed;
        return ClueBattleRuleType.None;
    }

    public ActiveClueRule BuildActiveRule(ContextClueEntry parentClue)
    {
        ClueBattleRuleType rt = GetBattleRuleType();
        if (rt == ClueBattleRuleType.None) return null;
        return new ActiveClueRule
        {
            clueId = parentClue != null ? parentClue.id : string.Empty,
            interpretationId = id ?? string.Empty,
            color = GetCardColor(),
            ruleType = rt,
            ruleValue = ruleValue,
            badgeName = !string.IsNullOrWhiteSpace(ruleBadgeName) ? ruleBadgeName.Trim() : DisplayStanceName,
            description = !string.IsNullOrWhiteSpace(ruleDescription) ? ruleDescription.Trim() : summary,
            sourceLabel = parentClue != null ? parentClue.DisplayTitle : string.Empty
        };
    }

    public string FormatEffectSummary()
    {
        List<string> parts = new List<string>();
        if (GetBattleRuleType() != ClueBattleRuleType.None)
        {
            string badge = !string.IsNullOrWhiteSpace(ruleBadgeName) ? ruleBadgeName.Trim() : DisplayStanceName;
            parts.Add($"加成【{badge}】");
        }
        if (initialBarrierReduction > 0) parts.Add($"开局心防 -{initialBarrierReduction}");
        if (bonusStability > 0) parts.Add($"稳定度 +{bonusStability}");
        if (initialDistanceShift < 0) parts.Add($"初始距离靠近 {Mathf.Abs(initialDistanceShift)} 格");
        else if (initialDistanceShift > 0) parts.Add($"初始距离拉远 {initialDistanceShift} 格");
        if (!string.IsNullOrWhiteSpace(unlockMessageId)) parts.Add("解锁专属话术");
        if (parts.Count == 0) parts.Add("多义洞察视角");
        return string.Join(" · ", parts);
    }
}

[Serializable]
public class ContextClueEntry
{
    public string id;
    public string title;
    public string summary;
    public string quote;
    public string sourceLabel;
    public string sourceLinkId;
    public string targetCaseId;
    public int contextTurnCost = 1;
    public int initialBarrierReduction;
    public int bonusStability;
    public int initialDistanceShift;
    public string unlockMessageId;
    public string battleOpeningNote;
    public string emitFlag;
    public ClueInterpretationEntry[] interpretations;

    public string DisplayTitle => !string.IsNullOrWhiteSpace(title) ? title.Trim() : id;
    public bool HasInterpretations => interpretations != null && interpretations.Length > 0;

    public ClueInterpretationEntry FindInterpretation(string interpretationId)
    {
        if (!HasInterpretations) return null;
        if (!string.IsNullOrWhiteSpace(interpretationId))
        {
            string key = interpretationId.Trim();
            for (int i = 0; i < interpretations.Length; i++)
            {
                if (interpretations[i] != null &&
                    string.Equals(interpretations[i].id, key, StringComparison.OrdinalIgnoreCase))
                    return interpretations[i];
            }
        }
        for (int i = 0; i < interpretations.Length; i++)
        {
            if (interpretations[i] != null) return interpretations[i];
        }
        return null;
    }

    public int GetEffectiveTurnCost(string selectedInterpretationId = null)
    {
        ClueInterpretationEntry interp = FindInterpretation(selectedInterpretationId);
        if (interp != null) return Mathf.Max(0, interp.contextTurnCost);
        return Mathf.Max(0, contextTurnCost);
    }

    public string ScopeLabel => targetCaseId?.Trim() switch
    {
        "case_xiaolin" => "小林专属",
        "case_mom" => "妈妈专属",
        "case_xujing" => "许静专属",
        null or "" => "正式对战通用",
        _ => "限定对话"
    };

    public bool AppliesToCase(SessionCaseSO caseConfig)
    {
        if (caseConfig == null) return true;
        if (caseConfig.isTrainingStage) return false;
        if (string.IsNullOrWhiteSpace(targetCaseId)) return true;
        return string.Equals(targetCaseId.Trim(), caseConfig.caseId, StringComparison.OrdinalIgnoreCase);
    }

    public string FormatEffectSummary(string selectedInterpretationId = null)
    {
        ClueInterpretationEntry interp = FindInterpretation(selectedInterpretationId);
        if (interp != null) return interp.FormatEffectSummary();

        List<string> parts = new List<string>();
        if (initialBarrierReduction > 0) parts.Add($"开局心防 -{initialBarrierReduction}");
        if (bonusStability > 0) parts.Add($"稳定度 +{bonusStability}");
        if (initialDistanceShift < 0) parts.Add($"初始距离靠近 {Mathf.Abs(initialDistanceShift)} 格");
        else if (initialDistanceShift > 0) parts.Add($"初始距离拉远 {initialDistanceShift} 格");
        if (!string.IsNullOrWhiteSpace(unlockMessageId)) parts.Add("解锁专属话术");
        if (parts.Count == 0) parts.Add("对话洞察线索");
        return string.Join(" · ", parts);
    }
}

[Serializable]
public class ContextClueFileDto
{
    public ContextClueEntry[] clues;
}

/// <summary>单段内联 [[clue:id|高亮文案]] 在富文本字符串中的精确字符索引范围</summary>
public struct ParsedClueSpan
{
    public string ClueId;
    public string DisplayText;
    public int RichStartIndex;
    public int RichEndIndex;
}

/// <summary>
/// 外部上下文线索注册表与内联标记解析器（纯 JSON 驱动）：
/// - 自动加载 Resources/GameData/clues.json，并支持各阶段目录附带 clues.json 扩展；
/// - 统一解析正文/评论/聊天消息中的 [[clue:id|高亮文案]] 内联标记；
/// - 若文案中出现未在 clues.json 预定义的 id，自动生成可用兜底条目，方便策划边写边测。
/// </summary>
public static class ContextClueRegistry
{
    private const string DefaultResourcePath = "GameData/clues";
    private const string TagPrefix = "[[clue:";
    private const string TagSuffix = "]]";

    public const string UncollectedRichColorHex = "#92623D";
    public const string CollectedRichColorHex = "#427568";

    private static readonly Dictionary<string, ContextClueEntry> Entries = new Dictionary<string, ContextClueEntry>(StringComparer.OrdinalIgnoreCase);
    private static readonly List<string> OrderedIds = new List<string>();
    private static bool defaultLoaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Reset()
    {
        Entries.Clear();
        OrderedIds.Clear();
        defaultLoaded = false;
    }

    public static void EnsureDefaultLoaded()
    {
        if (defaultLoaded) return;
        defaultLoaded = true;
        RegisterFromResources(DefaultResourcePath);
    }

    public static void RegisterFromResources(string resourcePath)
    {
        if (string.IsNullOrWhiteSpace(resourcePath)) return;
        TextAsset asset = Resources.Load<TextAsset>(resourcePath);
        if (asset == null || string.IsNullOrWhiteSpace(asset.text)) return;
        RegisterFromJsonText(asset.text);
    }

    public static void RegisterFromJsonText(string jsonText)
    {
        if (string.IsNullOrWhiteSpace(jsonText)) return;
        ContextClueFileDto dto = JsonUtility.FromJson<ContextClueFileDto>(jsonText);
        if (dto == null || dto.clues == null) return;

        for (int i = 0; i < dto.clues.Length; i++)
        {
            ContextClueEntry item = dto.clues[i];
            if (item == null || string.IsNullOrWhiteSpace(item.id)) continue;
            string key = item.id.Trim();
            item.id = key;
            if (!Entries.ContainsKey(key))
                OrderedIds.Add(key);
            Entries[key] = item;
        }
    }

    public static ContextClueEntry Get(string clueId)
    {
        EnsureDefaultLoaded();
        if (string.IsNullOrWhiteSpace(clueId)) return null;
        Entries.TryGetValue(clueId.Trim(), out ContextClueEntry entry);
        return entry;
    }

    public static List<ContextClueEntry> GetAllEntries()
    {
        EnsureDefaultLoaded();
        List<ContextClueEntry> list = new List<ContextClueEntry>(OrderedIds.Count);
        for (int i = 0; i < OrderedIds.Count; i++)
        {
            if (Entries.TryGetValue(OrderedIds[i], out ContextClueEntry entry) && entry != null)
                list.Add(entry);
        }
        return list;
    }

    /// <summary>获取已有线索配置，若未在 JSON 中定义则按内联原文自动生成一个可挂载兜底条目</summary>
    public static ContextClueEntry GetOrCreateFallback(
        string clueId,
        string fallbackQuote,
        string sourceLabel = null,
        string sourceLinkId = null)
    {
        EnsureDefaultLoaded();
        if (string.IsNullOrWhiteSpace(clueId)) return null;
        string key = clueId.Trim();

        if (Entries.TryGetValue(key, out ContextClueEntry existing) && existing != null)
        {
            if (string.IsNullOrWhiteSpace(existing.quote) && !string.IsNullOrWhiteSpace(fallbackQuote))
                existing.quote = fallbackQuote.Trim();
            if (string.IsNullOrWhiteSpace(existing.sourceLabel) && !string.IsNullOrWhiteSpace(sourceLabel))
                existing.sourceLabel = sourceLabel.Trim();
            if (string.IsNullOrWhiteSpace(existing.sourceLinkId) && !string.IsNullOrWhiteSpace(sourceLinkId))
                existing.sourceLinkId = sourceLinkId.Trim();
            return existing;
        }

        string quote = string.IsNullOrWhiteSpace(fallbackQuote) ? key : fallbackQuote.Trim();
        string title = quote.Length > 14 ? quote.Substring(0, 14) + "…" : quote;

        ContextClueEntry created = new ContextClueEntry
        {
            id = key,
            title = title,
            summary = "从对话或外链中摘录的关键上下文片段。",
            quote = quote,
            sourceLabel = string.IsNullOrWhiteSpace(sourceLabel) ? "外部摘录" : sourceLabel.Trim(),
            sourceLinkId = sourceLinkId ?? string.Empty,
            targetCaseId = string.Empty,
            contextTurnCost = 0,
            initialBarrierReduction = 2,
            battleOpeningNote = $"已载入上下文【{title}】：开局心防 -2"
        };

        OrderedIds.Add(key);
        Entries[key] = created;
        return created;
    }

    /// <summary>快速检测文本中是否包含任意 [[clue:...]] 标记</summary>
    public static bool ContainsClueMarkup(string rawText)
    {
        return !string.IsNullOrEmpty(rawText) &&
               rawText.IndexOf(TagPrefix, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>剔除 [[clue:id|高亮文案]] 标记，只保留人类可读的纯文本（用于侧栏摘要、打字时长计算等）</summary>
    public static string StripClueMarkup(string rawText)
    {
        if (string.IsNullOrEmpty(rawText)) return string.Empty;
        if (!ContainsClueMarkup(rawText)) return rawText;

        StringBuilder sb = new StringBuilder(rawText.Length);
        int cursor = 0;
        while (cursor < rawText.Length)
        {
            int start = rawText.IndexOf(TagPrefix, cursor, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                sb.Append(rawText, cursor, rawText.Length - cursor);
                break;
            }

            if (start > cursor)
                sb.Append(rawText, cursor, start - cursor);

            int end = rawText.IndexOf(TagSuffix, start + TagPrefix.Length, StringComparison.Ordinal);
            if (end < 0)
            {
                sb.Append(rawText, start, rawText.Length - start);
                break;
            }

            string inner = rawText.Substring(start + TagPrefix.Length, end - (start + TagPrefix.Length));
            ParseClueTagInner(inner, out string clueId, out string displayText);
            sb.Append(displayText);
            cursor = end + TagSuffix.Length;
        }

        return sb.ToString();
    }

    /// <summary>收集文本中出现的全部线索 ID（去重保序）</summary>
    public static void CollectClueIds(string rawText, List<string> outputIds)
    {
        if (outputIds == null || string.IsNullOrEmpty(rawText) || !ContainsClueMarkup(rawText)) return;

        int cursor = 0;
        while (cursor < rawText.Length)
        {
            int start = rawText.IndexOf(TagPrefix, cursor, StringComparison.OrdinalIgnoreCase);
            if (start < 0) break;

            int end = rawText.IndexOf(TagSuffix, start + TagPrefix.Length, StringComparison.Ordinal);
            if (end < 0) break;

            string inner = rawText.Substring(start + TagPrefix.Length, end - (start + TagPrefix.Length));
            ParseClueTagInner(inner, out string clueId, out _);
            if (!string.IsNullOrEmpty(clueId) && !outputIds.Contains(clueId))
                outputIds.Add(clueId);

            cursor = end + TagSuffix.Length;
        }
    }

    /// <summary>收集某条外链（正文、导语及全部评论）中的所有可提取线索 ID</summary>
    public static List<string> CollectClueIdsInLink(ExternalLinkEntry entry)
    {
        List<string> ids = new List<string>();
        if (entry == null) return ids;

        CollectClueIds(entry.subtitle, ids);
        CollectClueIds(entry.postBody, ids);
        if (entry.comments != null)
        {
            for (int i = 0; i < entry.comments.Length; i++)
            {
                ExternalLinkComment c = entry.comments[i];
                if (c == null) continue;
                CollectClueIds(c.content, ids);
                if (c.replies != null)
                {
                    for (int j = 0; j < c.replies.Length; j++)
                    {
                        if (c.replies[j] != null && c.replies[j].Visible)
                            CollectClueIds(c.replies[j].content, ids);
                    }
                }
            }
        }
        return ids;
    }

    /// <summary>
    /// 将含 [[clue:id|高亮文案]] 的原始文本构造成带颜色富文本字符串，并输出每个线索片段在富文本中的精确起止索引
    /// （供 InlineClueTextHighlighter 悬停提示与点击命中检测）。
    /// </summary>
    public static string BuildRichTextWithSpans(
        string rawText,
        Func<string, bool> isCollectedPredicate,
        out List<ParsedClueSpan> spans, int hoveredSpan = -1)
    {
        spans = new List<ParsedClueSpan>();
        if (string.IsNullOrEmpty(rawText)) return string.Empty;
        if (!ContainsClueMarkup(rawText)) return rawText;

        StringBuilder sb = new StringBuilder(rawText.Length + 64);
        int cursor = 0;
        while (cursor < rawText.Length)
        {
            int start = rawText.IndexOf(TagPrefix, cursor, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                sb.Append(rawText, cursor, rawText.Length - cursor);
                break;
            }

            if (start > cursor)
                sb.Append(rawText, cursor, start - cursor);

            int end = rawText.IndexOf(TagSuffix, start + TagPrefix.Length, StringComparison.Ordinal);
            if (end < 0)
            {
                sb.Append(rawText, start, rawText.Length - start);
                break;
            }

            string inner = rawText.Substring(start + TagPrefix.Length, end - (start + TagPrefix.Length));
            ParseClueTagInner(inner, out string clueId, out string displayText);

            if (string.IsNullOrEmpty(clueId))
            {
                sb.Append(displayText);
                cursor = end + TagSuffix.Length;
                continue;
            }

            bool collected = isCollectedPredicate != null && isCollectedPredicate(clueId);
            string colorHex = spans.Count == hoveredSpan
                ? (collected ? "#00785B" : "#C35409")
                : (collected ? CollectedRichColorHex : UncollectedRichColorHex);
            string prefixTag = $"<color={colorHex}>";
            const string suffixTag = "</color>";

            sb.Append(prefixTag);
            int spanStart = sb.Length;
            sb.Append(displayText);
            int spanEnd = sb.Length;
            sb.Append(suffixTag);

            spans.Add(new ParsedClueSpan
            {
                ClueId = clueId,
                DisplayText = displayText,
                RichStartIndex = spanStart,
                RichEndIndex = spanEnd
            });

            cursor = end + TagSuffix.Length;
        }

        return sb.ToString();
    }

    private static void ParseClueTagInner(string inner, out string clueId, out string displayText)
    {
        clueId = string.Empty;
        displayText = string.Empty;
        if (string.IsNullOrWhiteSpace(inner)) return;

        int pipe = inner.IndexOf('|');
        if (pipe >= 0)
        {
            clueId = inner.Substring(0, pipe).Trim();
            displayText = inner.Substring(pipe + 1);
        }
        else
        {
            clueId = inner.Trim();
            ContextClueEntry existing = Get(clueId);
            displayText = existing != null && !string.IsNullOrWhiteSpace(existing.quote)
                ? existing.quote
                : (existing != null ? existing.DisplayTitle : clueId);
        }
    }
}
