using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// JSON 战役配置体检器：
/// 在 GameDataLoader 加载完毕后自动核查所有阶段、剧情节点、关卡与卡牌引用的完整性，
/// 提前发现拼错的 ID、空台词或断链跳转，降低内容扩展时的排查成本。
/// </summary>
public static class GameDataValidator
{
    public struct ValidationReport
    {
        public int ErrorCount;
        public int WarningCount;
    }

    public static ValidationReport Validate(LoadedCampaignData data, bool logSummary = true)
    {
        ValidationReport report = new ValidationReport();
        if (data == null)
        {
            Debug.LogError("[GameDataValidator] LoadedCampaignData 为空，无法体检。");
            report.ErrorCount++;
            return report;
        }

        if (data.EntryStage == null)
        {
            Debug.LogError("[GameDataValidator] 未解析到有效的 entryStageId，游戏启动后将无阶段可载入。");
            report.ErrorCount++;
        }

        ValidateMessages(data.Messages, ref report);
        ValidateCases(data.Cases, ref report);
        ValidateStories(data.Stories, ref report);
        ValidateStages(data.Stages, ref report);
        ValidateClues(data, ref report);

        if (logSummary)
        {
            if (report.ErrorCount == 0 && report.WarningCount == 0)
                Debug.Log("[GameDataValidator] 配置文件体检通过（0 错误 / 0 警告）。");
            else
                Debug.LogWarning($"[GameDataValidator] 配置文件体检完成：{report.ErrorCount} 错误 / {report.WarningCount} 警告，请检查上方明细。");
        }

        return report;
    }

    private static void ValidateMessages(Dictionary<string, MessageSO> messages, ref ValidationReport report)
    {
        foreach (var kv in messages)
        {
            MessageSO msg = kv.Value;
            if (msg == null) continue;
            if (string.IsNullOrWhiteSpace(msg.displayName))
            {
                Debug.LogWarning($"[GameDataValidator] 卡牌 '{msg.id}' 缺少 displayName。");
                report.WarningCount++;
            }
            if (msg.agentLines == null || msg.agentLines.Length == 0)
            {
                Debug.LogWarning($"[GameDataValidator] 卡牌 '{msg.id}' 缺少 agentLines 对话台词。");
                report.WarningCount++;
            }
        }
    }

    private static void ValidateCases(Dictionary<string, SessionCaseSO> cases, ref ValidationReport report)
    {
        foreach (var kv in cases)
        {
            SessionCaseSO c = kv.Value;
            if (c == null) continue;

            bool hasInitialCards = (c.starterMessages != null && c.starterMessages.Count > 0) ||
                                   (c.starterHand != null && c.starterHand.Count > 0);
            if (!hasInitialCards)
            {
                Debug.LogError($"[GameDataValidator] 对战关 '{c.caseId}' 的 starterMessages 与 starterHand 均为空，开局将抽不到牌。");
                report.ErrorCount++;
            }
            if (c.UsesFusion)
            {
                foreach (var role in new[] { FusionRole.Confide, FusionRole.Listen, FusionRole.Empathy, FusionRole.Truth })
                    if (c.FusionCard(role) == null)
                    {
                        Debug.LogError($"关卡 {c.caseId} 缺少 {role} 配置");
                        report.ErrorCount++;
                    }
            }
            else if (c.intentLoop == null || c.intentLoop.Count == 0)
            {
                Debug.LogWarning($"[GameDataValidator] 对战关 '{c.caseId}' 的 intentLoop 为空，对方回合不会触发意图。");
                report.WarningCount++;
            }
            if (c.initialDistance > c.maxDistance)
            {
                Debug.LogWarning($"[GameDataValidator] 对战关 '{c.caseId}' 的 initialDistance ({c.initialDistance}) 大于 maxDistance ({c.maxDistance})。");
                report.WarningCount++;
            }
            if (c.battleTraits != null)
            {
                for (int t = 0; t < c.battleTraits.Count; t++)
                {
                    PartnerBattleTrait trait = c.battleTraits[t];
                    if (trait != null && trait.type == PartnerTraitType.None)
                    {
                        Debug.LogWarning($"[GameDataValidator] 对战关 '{c.caseId}' 存在未识别类型的 battleTrait '{trait.displayName}'。");
                        report.WarningCount++;
                    }
                }
            }
        }
    }

    private static void ValidateStories(Dictionary<string, StoryDialogueSO> stories, ref ValidationReport report)
    {
        foreach (var kv in stories)
        {
            StoryDialogueSO story = kv.Value;
            if (story == null) continue;

            if (story.FindNode(story.entryNodeId) == null)
            {
                Debug.LogError($"[GameDataValidator] 剧情 '{story.storyId}' 找不到入口节点 entryNodeId='{story.entryNodeId}'。");
                report.ErrorCount++;
            }

            if (story.nodes == null) continue;
            for (int i = 0; i < story.nodes.Count; i++)
            {
                StoryDialogueNode node = story.nodes[i];
                if (node == null || node.replyOptions == null) continue;
                for (int r = 0; r < node.replyOptions.Count; r++)
                {
                    StoryReplyOption opt = node.replyOptions[r];
                    if (opt == null) continue;
                    if (!string.IsNullOrWhiteSpace(opt.nextNodeId) && story.FindNode(opt.nextNodeId) == null)
                    {
                        Debug.LogError($"[GameDataValidator] 剧情 '{story.storyId}' 节点 '{node.nodeId}' 的选项跳转到了不存在的节点 '{opt.nextNodeId}'。");
                        report.ErrorCount++;
                    }
                }
            }
        }
    }

    private static void ValidateStages(Dictionary<string, StageConfigSO> stages, ref ValidationReport report)
    {
        foreach (var kv in stages)
        {
            StageConfigSO stage = kv.Value;
            if (stage == null) continue;

            if (stage.initialConversations != null)
            {
                for (int i = 0; i < stage.initialConversations.Count; i++)
                    ValidateStageEntry(stage.stageId, stage.initialConversations[i], ref report);
            }

            if (stage.eventRules != null)
            {
                for (int i = 0; i < stage.eventRules.Count; i++)
                {
                    StageEventRule rule = stage.eventRules[i];
                    if (rule == null || rule.actions == null) continue;
                    for (int a = 0; a < rule.actions.Count; a++)
                    {
                        StageRuleAction act = rule.actions[a];
                        if (act == null) continue;
                        if (act.actionType == StageActionType.PopConversation)
                            ValidateStageEntry(stage.stageId, act.conversationEntry, ref report);
                    }
                }
            }
        }
    }

    private static void ValidateStageEntry(string stageId, StageConversationEntry entry, ref ValidationReport report)
    {
        if (entry == null) return;
        if (entry.initialMode == ConversationMode.Battle && entry.battleCase == null)
        {
            Debug.LogError($"[GameDataValidator] 阶段 '{stageId}' 的会话 '{entry.conversationId}' 为 Battle 模式但未解析到 battleCase。");
            report.ErrorCount++;
        }
        if (entry.initialMode == ConversationMode.StoryChat && entry.storyDialogue == null)
        {
            Debug.LogError($"[GameDataValidator] 阶段 '{stageId}' 的会话 '{entry.conversationId}' 为 StoryChat 模式但未解析到 storyDialogue。");
            report.ErrorCount++;
        }
    }

    private static void ValidateClues(LoadedCampaignData data, ref ValidationReport report)
    {
        List<ContextClueEntry> clues = ContextClueRegistry.GetAllEntries();
        for (int i = 0; i < clues.Count; i++)
        {
            ContextClueEntry clue = clues[i];
            if (clue == null) continue;
            if (!string.IsNullOrWhiteSpace(clue.targetCaseId) && !data.Cases.ContainsKey(clue.targetCaseId.Trim()))
            {
                Debug.LogWarning($"[GameDataValidator] 线索 '{clue.id}' 指向了不存在的对战关 targetCaseId='{clue.targetCaseId}'。");
                report.WarningCount++;
            }
            if (!string.IsNullOrWhiteSpace(clue.unlockMessageId) && !data.Messages.ContainsKey(clue.unlockMessageId.Trim()))
            {
                Debug.LogWarning($"[GameDataValidator] 线索 '{clue.id}' 指向了不存在的解锁卡牌 unlockMessageId='{clue.unlockMessageId}'。");
                report.WarningCount++;
            }
            if (clue.interpretations != null)
            {
                for (int k = 0; k < clue.interpretations.Length; k++)
                {
                    ClueInterpretationEntry interp = clue.interpretations[k];
                    if (interp == null) continue;
                    if (!string.IsNullOrWhiteSpace(interp.unlockMessageId) && !data.Messages.ContainsKey(interp.unlockMessageId.Trim()))
                    {
                        Debug.LogWarning($"[GameDataValidator] 线索 '{clue.id}' 的视角 '{interp.id}' 指向了不存在的解锁卡牌 unlockMessageId='{interp.unlockMessageId}'。");
                        report.WarningCount++;
                    }
                }
            }
        }
    }
}
