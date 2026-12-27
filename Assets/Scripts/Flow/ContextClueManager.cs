using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 外部上下文采集与挂载管理器（纯 C# 运行时状态服务）：
/// - 维护玩家已从外链/聊天中提取的上下文线索集合（Collected）与已勾选挂载进对战的集合（Mounted）；
/// - 同时准备一条线索。融合关只在开战时读取所选解读，局中切换留待下场或重开。
/// </summary>
public static class ContextClueManager
{
    private static readonly List<string> CollectedOrder = new List<string>();
    private static readonly HashSet<string> CollectedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static readonly List<string> MountedOrder = new List<string>();
    private static readonly HashSet<string> MountedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> SelectedInterpretations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public static int CollectedCount => CollectedOrder.Count;
    public static int MountedCount => MountedOrder.Count;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetAll()
    {
        CollectedOrder.Clear();
        CollectedSet.Clear();
        MountedOrder.Clear();
        MountedSet.Clear();
        SelectedInterpretations.Clear();
    }

    public static bool IsCollected(string clueId)
    {
        if (string.IsNullOrWhiteSpace(clueId)) return false;
        return CollectedSet.Contains(clueId.Trim());
    }

    public static bool IsMounted(string clueId)
    {
        if (string.IsNullOrWhiteSpace(clueId)) return false;
        return MountedSet.Contains(clueId.Trim());
    }

    /// <summary>
    /// 提取一条外部上下文线索。
    /// 返回 true 表示本次为新提取；false 表示此前已经提取过。
    /// </summary>
    public static bool Collect(
        string clueId,
        string fallbackQuote,
        string sourceLabel,
        string sourceLinkId,
        out ContextClueEntry resolvedEntry)
    {
        resolvedEntry = null;
        if (string.IsNullOrWhiteSpace(clueId)) return false;

        string key = clueId.Trim();
        resolvedEntry = ContextClueRegistry.GetOrCreateFallback(key, fallbackQuote, sourceLabel, sourceLinkId);
        if (resolvedEntry == null) return false;

        bool isNew = CollectedSet.Add(key);
        if (isNew)
            CollectedOrder.Add(key);

        GameEventBus.Publish(new ContextClueCollectedEvent(key, resolvedEntry, isNew));
        return isNew;
    }

    /// <summary>返回当前已提取的全部线索条目（按提取先后排序）</summary>
    public static List<ContextClueEntry> GetCollectedEntries()
    {
        List<ContextClueEntry> list = new List<ContextClueEntry>(CollectedOrder.Count);
        for (int i = 0; i < CollectedOrder.Count; i++)
        {
            ContextClueEntry entry = ContextClueRegistry.Get(CollectedOrder[i]);
            if (entry != null) list.Add(entry);
        }
        return list;
    }

    /// <summary>返回当前全部已勾选挂载的线索条目</summary>
    public static List<ContextClueEntry> GetMountedEntries()
    {
        List<ContextClueEntry> list = new List<ContextClueEntry>(MountedOrder.Count);
        for (int i = 0; i < MountedOrder.Count; i++)
        {
            ContextClueEntry entry = ContextClueRegistry.Get(MountedOrder[i]);
            if (entry != null) list.Add(entry);
        }
        return list;
    }

    public static string GetSelectedInterpretationId(string clueId)
    {
        if (string.IsNullOrWhiteSpace(clueId)) return string.Empty;
        string key = clueId.Trim();
        if (SelectedInterpretations.TryGetValue(key, out string interpId) && !string.IsNullOrWhiteSpace(interpId))
            return interpId;

        ContextClueEntry entry = ContextClueRegistry.Get(key);
        ClueInterpretationEntry def = entry?.FindInterpretation(null);
        return def != null ? def.id : string.Empty;
    }

    public static ClueInterpretationEntry GetSelectedInterpretation(ContextClueEntry entry)
    {
        if (entry == null || !entry.HasInterpretations) return null;
        string chosenId = GetSelectedInterpretationId(entry.id);
        return entry.FindInterpretation(chosenId);
    }

    /// <summary>设置某条上下文线索的语义解读立场（若尚未提取则同步收录）</summary>
    public static bool CollectWithInterpretation(
        string clueId,
        string interpretationId,
        string fallbackQuote,
        string sourceLabel,
        string sourceLinkId,
        out ContextClueEntry resolvedEntry,
        out bool isNewlyCollected)
    {
        resolvedEntry = null;
        isNewlyCollected = false;
        if (string.IsNullOrWhiteSpace(clueId)) return false;

        string key = clueId.Trim();
        resolvedEntry = ContextClueRegistry.GetOrCreateFallback(key, fallbackQuote, sourceLabel, sourceLinkId);
        if (resolvedEntry == null) return false;

        ClueInterpretationEntry interp = resolvedEntry.FindInterpretation(interpretationId);
        if (interp != null)
            SelectedInterpretations[key] = interp.id;

        isNewlyCollected = CollectedSet.Add(key);
        if (isNewlyCollected)
            CollectedOrder.Add(key);

        GameEventBus.Publish(new ContextClueCollectedEvent(key, resolvedEntry, isNewlyCollected));
        if (interp != null)
            GameEventBus.Publish(new ContextClueInterpretationChangedEvent(key, interp.id));
        return true;
    }

    /// <summary>在上下文库中切换已提取线索的解读视角（已挂载且新视角会超支轮数时返回 false）</summary>
    public static bool TrySetInterpretation(string clueId, string interpretationId, SessionCaseSO activeCase, out string failReason)
    {
        failReason = null;
        if (string.IsNullOrWhiteSpace(clueId))
        {
            failReason = "线索编号无效";
            return false;
        }

        string key = clueId.Trim();
        ContextClueEntry entry = ContextClueRegistry.Get(key);
        if (entry == null || !entry.HasInterpretations)
        {
            failReason = "该线索无可选解读视角";
            return false;
        }

        ClueInterpretationEntry nextInterp = entry.FindInterpretation(interpretationId);
        if (nextInterp == null)
        {
            failReason = "未找到目标解读视角";
            return false;
        }

        string prevId = GetSelectedInterpretationId(key);
        if (string.Equals(prevId, nextInterp.id, StringComparison.OrdinalIgnoreCase))
            return true;

        if (MountedSet.Contains(key) && activeCase != null && !activeCase.UsesFusion && activeCase.maxContextTurns > 0 && entry.AppliesToCase(activeCase))
        {
            int oldCost = entry.GetEffectiveTurnCost(prevId);
            int newCost = Mathf.Max(0, nextInterp.contextTurnCost);
            int nextTotal = ComputeMountedTurnCost(activeCase) - oldCost + newCost;
            if (activeCase.maxContextTurns - nextTotal < 1)
            {
                failReason = $"切换此视角需额外占用轮数，本场至少需保留 1 轮上下文（基础 {activeCase.maxContextTurns} 轮）";
                return false;
            }
        }

        SelectedInterpretations[key] = nextInterp.id;
        GameEventBus.Publish(new ContextClueInterpretationChangedEvent(key, nextInterp.id));
        if (MountedSet.Contains(key))
            GameEventBus.Publish(new ContextClueMountChangedEvent(key, true, MountedOrder.Count, ComputeMountedTurnCost()));
        return true;
    }

    /// <summary>返回当前所有已挂载线索的上下文轮数总消耗（可选按指定对战关过滤适用项）</summary>
    public static int ComputeMountedTurnCost(SessionCaseSO caseConfig = null)
    {
        if (caseConfig != null && caseConfig.UsesFusion) return 0;
        int total = 0;
        for (int i = 0; i < MountedOrder.Count; i++)
        {
            ContextClueEntry entry = ContextClueRegistry.Get(MountedOrder[i]);
            if (entry == null) continue;
            if (caseConfig != null && !entry.AppliesToCase(caseConfig)) continue;
            total += entry.GetEffectiveTurnCost(GetSelectedInterpretationId(entry.id));
        }
        return total;
    }

    /// <summary>计算指定对战关挂载外部上下文后的实际可用上下文轮数（至少保留 1 轮）</summary>
    public static int ComputeEffectiveMaxContextTurns(SessionCaseSO caseConfig)
    {
        if (caseConfig == null || caseConfig.maxContextTurns <= 0) return 0;
        if (caseConfig.UsesFusion)
        {
            var mod = BuildModifierForCase(caseConfig, out _);
            int turns = caseConfig.maxContextTurns;
            if (mod?.ActiveRules != null)
                foreach (var rule in mod.ActiveRules)
                    if (rule.ruleType == ClueBattleRuleType.ExtraContextTurn)
                        turns += Mathf.Max(0, rule.ruleValue);
            return turns;
        }
        int cost = ComputeMountedTurnCost(caseConfig);
        return Mathf.Max(1, caseConfig.maxContextTurns - cost);
    }

    /// <summary>切换某条已提取线索的挂载状态；若会令当前关卡剩余轮数低于 1 轮则阻止并返回失败原因</summary>
    public static bool TryToggleMount(string clueId, SessionCaseSO activeCase, out bool nowMounted, out string failReason)
    {
        nowMounted = false;
        failReason = null;

        if (string.IsNullOrWhiteSpace(clueId))
        {
            failReason = "线索编号无效";
            return false;
        }

        string key = clueId.Trim();
        if (!CollectedSet.Contains(key))
        {
            failReason = "尚未提取该上下文线索";
            return false;
        }

        ContextClueEntry entry = ContextClueRegistry.Get(key);
        if (entry == null)
        {
            failReason = "未找到该线索数据";
            return false;
        }

        if (MountedSet.Contains(key))
        {
            MountedSet.Remove(key);
            MountedOrder.RemoveAll(id => string.Equals(id, key, StringComparison.OrdinalIgnoreCase));
            nowMounted = false;
            GameEventBus.Publish(new ContextClueMountChangedEvent(key, false, MountedOrder.Count, ComputeMountedTurnCost()));
            return true;
        }

        // 检查上下文窗口预算底线（若当前关有轮数限制且该线索适用于当前关，至少保留 1 轮上下文）
        if (activeCase != null && !activeCase.UsesFusion && activeCase.maxContextTurns > 0 && entry.AppliesToCase(activeCase))
        {
            int entryCost = entry.GetEffectiveTurnCost(GetSelectedInterpretationId(key));
            int nextCost = entryCost;
            if (activeCase.maxContextTurns - nextCost < 1)
            {
                failReason = $"上下文窗口不足：本场至少需保留 1 轮可用上下文（基础 {activeCase.maxContextTurns} 轮）";
                return false;
            }
        }

        // One preparation at a time. Switching does not discard the collected interpretation.
        foreach (string old in MountedOrder.ToArray())
        {
            MountedSet.Remove(old);
            MountedOrder.Remove(old);
            GameEventBus.Publish(new ContextClueMountChangedEvent(old, false, 0, 0));
        }
        MountedSet.Add(key);
        MountedOrder.Add(key);
        nowMounted = true;
        GameEventBus.Publish(new ContextClueMountChangedEvent(key, true, MountedOrder.Count, ComputeMountedTurnCost()));
        return true;
    }

    /// <summary>为即将开启的对战关组装 SessionContextModifier，并返回实际生效的上下文线索列表</summary>
    public static SessionContextModifier BuildModifierForCase(
        SessionCaseSO caseConfig,
        out List<ContextClueEntry> appliedClues,
        IReadOnlyDictionary<string, MessageSO> campaignMessages = null)
    {
        appliedClues = new List<ContextClueEntry>();
        if (caseConfig == null || MountedOrder.Count == 0) return null;

        SessionContextModifier mod = new SessionContextModifier();
        for (int i = 0; i < MountedOrder.Count; i++)
        {
            ContextClueEntry entry = ContextClueRegistry.Get(MountedOrder[i]);
            if (entry == null || !entry.AppliesToCase(caseConfig)) continue;

            appliedClues.Add(entry);
            ClueInterpretationEntry interp = GetSelectedInterpretation(entry);
            if (interp != null)
            {
                if (!caseConfig.UsesFusion) mod.ContextTurnReduction += Mathf.Max(0, interp.contextTurnCost);
                mod.InitialBarrierReduction += Mathf.Max(0, interp.initialBarrierReduction);
                mod.BonusStability += interp.bonusStability;
                mod.InitialDistanceShift += interp.initialDistanceShift;

                ActiveClueRule activeRule = interp.BuildActiveRule(entry);
                if (activeRule != null)
                {
                    if (mod.ActiveRules == null) mod.ActiveRules = new List<ActiveClueRule>();
                    mod.ActiveRules.Add(activeRule);
                }

                if (!string.IsNullOrWhiteSpace(interp.unlockMessageId))
                {
                    MessageSO bonusMsg = caseConfig.FindExtraMessage(interp.unlockMessageId);
                    if (bonusMsg == null && campaignMessages != null)
                        campaignMessages.TryGetValue(interp.unlockMessageId.Trim(), out bonusMsg);

                    if (bonusMsg != null)
                    {
                        if (mod.BonusMessages == null) mod.BonusMessages = new List<MessageSO>();
                        mod.BonusMessages.Add(bonusMsg);
                    }
                }
            }
            else
            {
                if (!caseConfig.UsesFusion) mod.ContextTurnReduction += Mathf.Max(0, entry.contextTurnCost);
                mod.InitialBarrierReduction += Mathf.Max(0, entry.initialBarrierReduction);
                mod.BonusStability += entry.bonusStability;
                mod.InitialDistanceShift += entry.initialDistanceShift;

                if (!string.IsNullOrWhiteSpace(entry.unlockMessageId))
                {
                    MessageSO bonusMsg = caseConfig.FindExtraMessage(entry.unlockMessageId);
                    if (bonusMsg == null && campaignMessages != null)
                        campaignMessages.TryGetValue(entry.unlockMessageId.Trim(), out bonusMsg);

                    if (bonusMsg != null)
                    {
                        if (mod.BonusMessages == null) mod.BonusMessages = new List<MessageSO>();
                        mod.BonusMessages.Add(bonusMsg);
                    }
                }
            }
        }

        return appliedClues.Count > 0 ? mod : null;
    }

    /// <summary>生成当前已挂载线索与解读视角的指纹串，用于检测玩家在战斗中途是否修改了挂载或解读视角</summary>
    public static string BuildMountedSignature(SessionCaseSO caseConfig)
    {
        if (MountedOrder.Count == 0) return string.Empty;
        List<string> ids = new List<string>();
        for (int i = 0; i < MountedOrder.Count; i++)
        {
            ContextClueEntry entry = ContextClueRegistry.Get(MountedOrder[i]);
            if (entry != null && (caseConfig == null || entry.AppliesToCase(caseConfig)))
            {
                string interpId = GetSelectedInterpretationId(entry.id);
                ids.Add(string.IsNullOrEmpty(interpId) ? entry.id : $"{entry.id}:{interpId}");
            }
        }
        ids.Sort(StringComparer.OrdinalIgnoreCase);
        return string.Join("|", ids);
    }

    /// <summary>统计某条外链中已提取 / 总计的线索数量</summary>
    public static void CountCollectedInLink(ExternalLinkEntry entry, out int collected, out int total)
    {
        List<string> ids = ContextClueRegistry.CollectClueIdsInLink(entry);
        total = ids.Count;
        collected = 0;
        for (int i = 0; i < ids.Count; i++)
        {
            if (IsCollected(ids[i])) collected++;
        }
    }
}
