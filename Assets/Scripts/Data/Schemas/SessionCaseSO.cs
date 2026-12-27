using System;
using System.Collections.Generic;
using UnityEngine;

public enum HandDrawMode
{
    Auto,                // 自动：融合关=留牌补至上限；经典关=回合末弃光、每轮定额抽牌
    RefillToLimit,       // 留牌跨轮保留，每回合补抽至手牌上限
    FixedDrawKeepHand,   // 留牌跨轮保留，每回合固定抽 handDrawCount 张（不超过手牌上限）
    FixedDrawDiscardEnd  // 回合结束弃光剩余手牌，下轮新抽 handDrawCount 张
}

public enum BattleScriptTrigger
{
    OnTurnStart,      // 进入第 N 回合开始时（turnNumber=0 表示任意回合）
    OnCardQueued,     // 玩家点选卡牌加入发送草稿时（可选限定 cardId）
    OnPlanModeFuse,   // 玩家点击「融合」按钮进入选素材模式时
    OnFused,          // 玩家成功融合出新卡牌时（可选限定融合产物 cardId）
    OnPlanModeDrop,   // 玩家点击「弃置」按钮进入选弃牌模式时
    OnTurnCommitted,  // 玩家完成一次发送/整理回合后（可选限定 turnNumber 或 cardId）
    OnBarrierZero,    // 对方心防首次归零时
    OnReadyForTruth   // 距离与心防同时归零、解锁「发送真心」时
}

[Serializable]
public class BattleScriptRule
{
    public string scriptName;
    public string onceGroup;
    public BattleScriptTrigger trigger = BattleScriptTrigger.OnTurnStart;
    [Min(0)] public int turnNumber;
    public string cardId;
    public bool triggerOnce = true;
    public bool lockDuringLines = true;
    [TextArea(1, 3)] public string[] lines;
}

[Serializable]
public struct MessageDeckEntry
{
    public MessageSO message;
    [Min(1)] public int count;
}

[Serializable]
public class CaseCardDialogueOverride
{
    public string messageId;
    public string[] agentLines;
    [TextArea(1, 3)] public string partnerSweetReply;
    [TextArea(1, 3)] public string partnerNormalReply;
    [TextArea(1, 3)] public string partnerBacklashReply;

    public bool HasAgentLines
    {
        get
        {
            if (agentLines == null || agentLines.Length == 0) return false;
            for (int i = 0; i < agentLines.Length; i++)
                if (!string.IsNullOrWhiteSpace(agentLines[i])) return true;
            return false;
        }
    }
}

[CreateAssetMenu(fileName = "Case_New", menuName = "Distance/Session Case Asset")]
public class SessionCaseSO : ScriptableObject
{
    [Header("单元剧信息")]
    public string caseId = "case_00";
    public string caseTitle = "训练关：基础对齐";
    public bool isTrainingStage;
    public string discoveryKey;
    public string discoveryMessageId;
    public int discoveryTurn;
    public string noiseMessageId;
    public int[] noiseTurns;
    public string[] noiseReplies;
    [TextArea(2, 4)] public string briefingText;

    [Header("联系人与左侧会话列表展示")]
    [Tooltip("左侧会话栏与顶栏显示的联系人昵称（留空则自动使用 caseTitle）")]
    public string contactName;
    [Tooltip("联系人专属头像（留空则使用默认对方头像）")]
    public Sprite contactAvatar;
    [Tooltip("该会话首次出现在左侧列表时，对方发出的首条来信（单条兼容字段）")]
    [TextArea(1, 3)] public string openingPartnerMessage;
    [Tooltip("对战开场时对方依次发出的多条开场白（支持 [[delay:秒数]] / [[hesitate]] / [[link:ID]] / [[clue:ID]]；非空时优先于单条 openingPartnerMessage）")]
    [TextArea(1, 3)] public List<string> openingPartnerMessages = new List<string>();

    public string DisplayContactName => string.IsNullOrWhiteSpace(contactName) ? caseTitle : contactName;

    public string[] GetOpeningPartnerLines()
    {
        List<string> lines = new List<string>();
        if (openingPartnerMessages != null && openingPartnerMessages.Count > 0)
        {
            for (int i = 0; i < openingPartnerMessages.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(openingPartnerMessages[i]))
                    lines.Add(openingPartnerMessages[i]);
            }
        }
        if (lines.Count == 0 && !string.IsNullOrWhiteSpace(openingPartnerMessage))
            lines.Add(openingPartnerMessage);
        return lines.ToArray();
    }

    [Header("距离轨道与心防设置")]
    [Min(2)] public int maxDistance = 4;
    [Min(1)] public int minLockedDistance = 1;
    [Min(1)] public int initialDistance = 3;
    [Min(1)] public int maxBarrier = 30;

    [Header("Agent 资源与上下文窗口")]
    [Min(1)] public int maxStability = 15;
    [Min(1)] public int tokensPerTurn = 3;
    [Tooltip("手牌上限（0 = 不限；融合关默认 5）")]
    [Min(0)] public int handLimit = 5;
    [Tooltip("每回合抽牌数（固定抽牌模式下每轮抽几张）")]
    [Min(1)] public int handDrawCount = 4;
    [Tooltip("抽牌与留牌规则（Auto=自动；RefillToLimit=留牌补至上限；FixedDrawKeepHand=留牌定额抽；FixedDrawDiscardEnd=回合末弃光定额抽）")]
    public HandDrawMode handDrawMode = HandDrawMode.Auto;
    [Tooltip("主动弃置 1 张手牌消耗的 Token（0 = 免费弃牌）")]
    [Min(0)] public int discardTokenCost = 1;
    [Tooltip("每回合最多主动弃牌张数（0 = 不限）")]
    [Min(0)] public int maxDiscardPerTurn = 0;
    [Tooltip("勾选后，本关发出的所有卡牌默认直接进入消耗堆而非弃牌堆")]
    public bool exhaustSentCards;
    [Tooltip("上下文窗口最大轮数（0 = 不限轮数；>0 = 超出即上下文溢出失败）")]
    [Min(0)] public int maxContextTurns = 10;

    [Header("开局四牌堆配置（手牌 / 抽牌堆 / 弃牌堆 / 消耗堆）")]
    [Tooltip("开局直接拿在手里的固定手牌（优先入首轮手牌）")]
    public List<MessageDeckEntry> starterHand = new List<MessageDeckEntry>();
    [Tooltip("初始抽牌堆（洗混后用于抽牌）")]
    public List<MessageDeckEntry> starterMessages = new List<MessageDeckEntry>();
    [Tooltip("初始弃牌堆（抽牌堆抽空重洗后会回到循环）")]
    public List<MessageDeckEntry> starterDiscard = new List<MessageDeckEntry>();
    [Tooltip("初始消耗堆（开局即处于已消耗状态，不会再被抽到）")]
    public List<MessageDeckEntry> starterExhaust = new List<MessageDeckEntry>();

    [Header("局内可注入的衍生消息库（如融合产物 / 情绪杂讯）")]
    public List<MessageSO> extraMessagePool = new List<MessageSO>();

    public bool UsesFusion =>
        (starterMessages != null && starterMessages.Exists(e => e.message != null &&
            (e.message.fusionRole == FusionRole.Express || e.message.fusionRole == FusionRole.Space))) ||
        (starterHand != null && starterHand.Exists(e => e.message != null &&
            (e.message.fusionRole == FusionRole.Express || e.message.fusionRole == FusionRole.Space)));

    public bool EffectiveDiscardHandOnEndTurn =>
        handDrawMode == HandDrawMode.FixedDrawDiscardEnd ||
        (handDrawMode == HandDrawMode.Auto && !UsesFusion);

    public bool EffectiveRefillToLimit =>
        handDrawMode == HandDrawMode.RefillToLimit ||
        (handDrawMode == HandDrawMode.Auto && UsesFusion);

    public MessageSO FusionCard(FusionRole role) =>
        extraMessagePool.Find(m => m != null && m.fusionRole == role);

    [Header("对方意图循环序列")]
    public List<PartnerIntentSO> intentLoop = new List<PartnerIntentSO>();

    [Header("对手性格特质 Buff（battleTraits）")]
    public List<PartnerBattleTrait> battleTraits = new List<PartnerBattleTrait>();

    [Header("本关专属卡牌台词与回信覆写（同一张卡在不同对话发不同话、收不同回信）")]
    public List<CaseCardDialogueOverride> cardDialogueOverrides = new List<CaseCardDialogueOverride>();

    [Header("局内教学 / 分步引导触发脚本（battleScripts）")]
    public List<BattleScriptRule> battleScripts = new List<BattleScriptRule>();

    public CaseCardDialogueOverride GetCardDialogueOverride(string messageId)
    {
        if (string.IsNullOrEmpty(messageId) || cardDialogueOverrides == null) return null;
        for (int i = 0; i < cardDialogueOverrides.Count; i++)
        {
            CaseCardDialogueOverride ov = cardDialogueOverrides[i];
            if (ov != null && ov.messageId == messageId) return ov;
        }
        return null;
    }

    public string[] ResolveAgentLines(MessageSO data)
    {
        if (data == null) return null;
        CaseCardDialogueOverride ov = GetCardDialogueOverride(data.id);
        if (ov != null && ov.HasAgentLines) return ov.agentLines;
        return data.agentLines;
    }

    public string ResolvePartnerReply(MessageSO data, DistanceFitState fit)
    {
        if (data == null) return null;
        CaseCardDialogueOverride ov = GetCardDialogueOverride(data.id);
        if (ov != null)
        {
            switch (fit)
            {
                case DistanceFitState.SweetSpot:
                    if (!string.IsNullOrWhiteSpace(ov.partnerSweetReply)) return ov.partnerSweetReply;
                    if (!string.IsNullOrWhiteSpace(ov.partnerNormalReply)) return ov.partnerNormalReply;
                    break;
                case DistanceFitState.Backlash:
                    if (!string.IsNullOrWhiteSpace(ov.partnerBacklashReply)) return ov.partnerBacklashReply;
                    if (!string.IsNullOrWhiteSpace(ov.partnerNormalReply)) return ov.partnerNormalReply;
                    break;
                default:
                    if (!string.IsNullOrWhiteSpace(ov.partnerNormalReply)) return ov.partnerNormalReply;
                    break;
            }
        }

        switch (fit)
        {
            case DistanceFitState.SweetSpot:
                return !string.IsNullOrWhiteSpace(data.partnerSweetReply) ? data.partnerSweetReply : data.partnerNormalReply;
            case DistanceFitState.Backlash:
                return !string.IsNullOrWhiteSpace(data.partnerBacklashReply) ? data.partnerBacklashReply : data.partnerNormalReply;
            default:
                return data.partnerNormalReply;
        }
    }

    /// <summary>按类型查找对手性格特质</summary>
    public PartnerBattleTrait FindTrait(PartnerTraitType traitType)
    {
        if (battleTraits == null) return null;
        for (int i = 0; i < battleTraits.Count; i++)
        {
            if (battleTraits[i] != null && battleTraits[i].type == traitType)
                return battleTraits[i];
        }
        return null;
    }

    /// <summary>按 ID 查找可注入的衍生消息资产</summary>
    public MessageSO FindExtraMessage(string messageId)
    {
        if (string.IsNullOrEmpty(messageId)) return null;
        for (int i = 0; i < extraMessagePool.Count; i++)
        {
            if (extraMessagePool[i] != null && extraMessagePool[i].id == messageId)
                return extraMessagePool[i];
        }
        return null;
    }
}
