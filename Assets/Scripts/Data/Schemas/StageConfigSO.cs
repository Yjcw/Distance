using System;
using System.Collections.Generic;
using UnityEngine;

public enum StageTriggerType
{
    OnStageStart,         // 进入本阶段时触发
    OnConversationOpened, // 玩家首次点开指定会话时触发
    OnStoryFlag,          // 某剧情对话发出指定 Flag 时触发
    OnBattleWon,          // 指定对战会话获胜并确认后触发
    OnBattleFailed        // 指定对战会话失败时触发
}

public enum StageActionType
{
    PopConversation,        // 在左侧置顶弹出一个新会话
    PushMessage,            // 向已有会话推送一条新消息（后台自动置顶+未读红点）
    SwitchConversationMode, // 切换指定会话的模式（如 ReadOnly -> StoryChat / Battle / ReadOnly）
    AdvanceToNextStage      // 推进至下一阶段 StageConfigSO
}

[Serializable]
public class StageConversationEntry
{
    public string conversationId = "conv_01";
    public string contactName;
    public Sprite contactAvatar;
    public ConversationMode initialMode = ConversationMode.StoryChat;
    public StoryDialogueSO storyDialogue;
    public SessionCaseSO battleCase;
    [TextArea(1, 2)] public string readOnlyHint = "该会话当前为只读状态 · 仅可回顾历史聊天记录";
    [TextArea(1, 2)] public string openingMessageOverride;
    public bool markUnreadOnAppear = true;
}

[Serializable]
public class StageRuleAction
{
    public StageActionType actionType = StageActionType.PopConversation;

    [Header("PopConversation 专用")]
    public StageConversationEntry conversationEntry;

    [Header("PushMessage / SwitchMode 专用")]
    public string targetConversationId;
    public string senderName;
    [TextArea(1, 3)] public string messageText;

    [Header("SwitchConversationMode 专用")]
    public ConversationMode targetMode = ConversationMode.ReadOnly;
    public StoryDialogueSO targetStoryDialogue;
    public SessionCaseSO targetBattleCase;
    public string targetReadOnlyHint = "本次会话已达成理解 · 仅可回顾历史记录";

    [Header("AdvanceToNextStage 专用（留空则使用阶段默认 nextStage）")]
    public StageConfigSO overrideNextStage;
}

[Serializable]
public class StageEventRule
{
    public string ruleName = "新触发规则";
    public StageTriggerType triggerType = StageTriggerType.OnStoryFlag;
    [Tooltip("限定触发的会话 ID（留空表示匹配任意会话）")]
    public string triggerConversationId;
    [Tooltip("当 triggerType 为 OnStoryFlag 时匹配的标记名")]
    public string triggerFlag;
    public string storyTime;
    public string unlockKey;
    public bool triggerOnce = true;
    [Min(0f)] public float delaySeconds = 0.8f;
    public List<StageRuleAction> actions = new List<StageRuleAction>();
}

/// <summary>
/// 章节/阶段配置资产：
/// 在 Inspector 中以数据表形式配置本阶段的初始对话、条件触发来信规则与下一阶段引用。
/// </summary>
[CreateAssetMenu(fileName = "Stage_New", menuName = "Distance/Stage Config Asset")]
public class StageConfigSO : ScriptableObject
{
    [Header("阶段信息")]
    public string stageId = "stage_01";
    public string stageTitle = "第一阶段 · 序章对齐";
    [Tooltip("可选：本阶段故事起始时刻（如 18:30 / 23:18）")]
    public string storyStartTime = "";
    [Tooltip("可选：本阶段故事日期（如 2026/12/26）")]
    public string storyDate = "";

    [Header("进入本阶段时自动载入左侧的初始会话")]
    public List<StageConversationEntry> initialConversations = new List<StageConversationEntry>();

    [Header("条件触发规则（满足条件后延迟弹出新消息/切模式/进下一阶段）")]
    public List<StageEventRule> eventRules = new List<StageEventRule>();

    [Header("下一阶段配置（可选）")]
    public StageConfigSO nextStage;
}
