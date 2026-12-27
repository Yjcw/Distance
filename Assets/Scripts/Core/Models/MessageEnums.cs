using System;

/// <summary>单场对话会话的结局状态</summary>
public enum SessionOutcome
{
    Ongoing,   // 对话进行中
    Completed, // 达成理解，成功发出核心真心话
    Failed     // 对话中断或超时失败
}

/// <summary>对话失败原因</summary>
public enum SessionFailReason
{
    None,
    ConnectionBroken, // 连接稳定度/对话耐心归零（对话破裂）
    ContextOverflow   // 上下文窗口轮数耗尽（超时/记忆截断）
}

/// <summary>状态机当前所处阶段</summary>
public enum SessionPhase
{
    NotStarted,
    AgentTurn,   // 玩家扮演的 Agent 操作轮
    PartnerTurn, // 对话对象回应轮
    Ended        // 会话结束
}

/// <summary>新卡牌颜色体系（取代旧 MessageCategory）：3 种可合并语调色 + 2 种特殊功能色</summary>
public enum CardColor
{
    Warm,    // 暖橙 (#EA580C)：靠近、共情破防、情感直球，相邻同色自动合并
    Cool,    // 青绿 (#0D9488)：留白退远、修复稳态、过牌控距，相邻同色自动合并
    Insight, // 靛紫 (#4F46E5)：桥接跨色合并、回费润滑、杂讯转化，相邻同色自动合并
    Rose,    // 玫瑰 (#E11D48)：真心底牌（0 费终结技，默认不合并）
    Gray     // 灰雾 (#64748B)：情绪/上下文杂讯（默认不合并，可被解读芯片吞噬）
}

/// <summary>单牌轻量排列角色（每张牌最多 1 个，控制阅读成本）</summary>
public enum CardSequenceRole
{
    None,     // 无特殊位置要求
    Opener,   // 起手：处于本轮首个气泡时触发额外效果
    Finisher, // 收尾：处于本轮最后一个气泡时触发额外效果
    Bridge    // 桥接：无视颜色，将左右紧邻的牌焊入同一条复合气泡
}

/// <summary>对手性格特质 Buff 类型（cases.json battleTraits）</summary>
public enum PartnerTraitType
{
    None,
    AntiSpam,  // 怕刷屏：本轮每独立发出 1 条气泡，对方心防 +value
    AntiEssay, // 拒小作文：单条气泡合并张数 >= threshold 时，连接稳定度 -value
    PathMine   // 敏锐边界：本轮意图危险格在中间经过（非跨格跳过）时触发反噬，稳定度 -value
}

/// <summary>外部上下文多义解读激活的局内被动规则类型</summary>
public enum ClueBattleRuleType
{
    None,
    BonusBarrierPerMerge,           // 每次触发同色/桥接合并气泡时，额外融化对方 ruleValue 点心防
    CoolProtectsNext,               // 若上一条气泡主色为青绿，下一条气泡免疫越界/路径反噬并回复 ruleValue 点稳定度
    DisableAutoMergeForPacketBonus, // 关闭自动合并；改为每独立发出 1 条气泡，额外融化对方 ruleValue 点心防
    AbsorbGrayNoise,                // 允许灰雾杂讯与相邻基础色合并并自动消耗，额外融化对方 ruleValue 点心防
    MergeTokenRefund,               // 每次触发合并气泡后返还 ruleValue 点 Token
    OpenerDrawBonus,                 // 每回合首个气泡结算后下轮额外抽 ruleValue 张牌
    PreferSpace, PreferExpress, // 兼容旧数据的枚举编号
    OpenWithSpace, OpenWithExpress, ListenBonus, EmpathyBonus,
    ConfideBonus, SpeakAfterSpace, StayWithEmpathy, DiscardDiscount, ExtraContextTurn
}

/// <summary>战斗状态栏 Buff 来源类型（用于统一渲染双方胶囊与悬停卡）</summary>
public enum BattleBuffSource
{
    PartnerTrait, // 对方性格
    ContextClue,  // 上下文解读
    TurnContext   // 当轮语境
}

/// <summary>过渡兼容用旧分类枚举（仅供 stage_02 及历史 JSON 自动映射到 CardColor）</summary>
public enum MessageCategory
{
    Approach,  // 试探与拉近 -> Warm
    Retreat,   // 留白与退让 -> Cool
    Resonate,  // 共鸣与直击 -> Warm
    Transform, // 语义对齐 / 转化杂讯 -> Insight
    CoreDraft, // 用户未发送的核心真心草稿 -> Rose
    Noise      // 情绪/上下文杂讯 -> Gray
}

/// <summary>某条消息在当前心理距离下的契合度</summary>
public enum DistanceFitState
{
    SweetSpot, // 恰到好处（甜蜜点强化）
    Normal,    // 普通效果
    Backlash,  // 越界反噬（说早了或太生分）
    Locked     // 条件未满足，暂不可发送
}

/// <summary>对手性格特质配置数据</summary>
[Serializable]
public class PartnerBattleTrait
{
    public PartnerTraitType type = PartnerTraitType.None;
    public string displayName;
    public string description;
    public int value = 2;
    public int threshold = 3;
}

/// <summary>局外上下文多义解读注入的局内被动规则</summary>
[Serializable]
public class ActiveClueRule
{
    public string clueId;
    public string interpretationId;
    public CardColor color = CardColor.Warm;
    public ClueBattleRuleType ruleType = ClueBattleRuleType.None;
    public int ruleValue;
    public string badgeName;
    public string description;
    public string sourceLabel;
}

/// <summary>战斗状态栏 Buff 单色线框图标类型（替代 Emoji 占位）</summary>
public enum BattleBuffIconType
{
    None,
    AntiSpam,
    AntiEssay,
    PathMine,
    MergeBonus,
    ShieldLeaf,
    MultiBubble,
    AbsorbNoise,
    TokenRefund,
    DrawSpark,
    SkipCheck
}

/// <summary>单张手牌在当前草稿队列语境下的动态高亮与融合提示状态（预览/实装 100% 同源）</summary>
public struct MessageCardDynamicContext
{
    public bool AbsorbGrayNoiseActive;
    public bool CanMergeWithDraftTail;
    public bool MergeBonusWillTrigger;
    public bool SequenceRoleWillTrigger;
    public int BonusBarrierDelta;
    public int BonusDistanceDelta;
    public int BonusStabilityDelta;
    public int BonusTokensDelta;
}

/// <summary>统一的战斗 Buff 胶囊与 Tooltip 展示模型</summary>
public sealed class BattleBuffDescriptor
{
    public string Id;
    public string BadgeText;
    public string Title;
    public string Description;
    public BattleBuffSource Source;
    public BattleBuffIconType IconType;
    public CardColor AccentColor;
    public bool IsWarningStyle;
}

/// <summary>CardColor 规则与旧分类兼容映射工具</summary>
public static class CardColorHelper
{
    public static bool IsBaseMergeableColor(CardColor color)
    {
        return color == CardColor.Warm || color == CardColor.Cool || color == CardColor.Insight;
    }

    public static CardColor FromLegacyCategory(MessageCategory category)
    {
        switch (category)
        {
            case MessageCategory.Approach:
            case MessageCategory.Resonate:
                return CardColor.Warm;
            case MessageCategory.Retreat:
                return CardColor.Cool;
            case MessageCategory.Transform:
                return CardColor.Insight;
            case MessageCategory.CoreDraft:
                return CardColor.Rose;
            case MessageCategory.Noise:
                return CardColor.Gray;
            default:
                return CardColor.Warm;
        }
    }

    public static MessageCategory ToLegacyCategory(CardColor color)
    {
        switch (color)
        {
            case CardColor.Warm: return MessageCategory.Approach;
            case CardColor.Cool: return MessageCategory.Retreat;
            case CardColor.Insight: return MessageCategory.Transform;
            case CardColor.Rose: return MessageCategory.CoreDraft;
            case CardColor.Gray: return MessageCategory.Noise;
            default: return MessageCategory.Approach;
        }
    }

    public static string GetShortLabel(CardColor color)
    {
        switch (color)
        {
            case CardColor.Warm: return "暖橙";
            case CardColor.Cool: return "青绿";
            case CardColor.Insight: return "靛紫";
            case CardColor.Rose: return "真心";
            case CardColor.Gray: return "杂讯";
            default: return "消息";
        }
    }

    public static string GetFullLabel(CardColor color)
    {
        switch (color)
        {
            case CardColor.Warm: return "暖橙 · 共情靠近";
            case CardColor.Cool: return "青绿 · 留白稳态";
            case CardColor.Insight: return "靛紫 · 洞察桥接";
            case CardColor.Rose: return "玫瑰 · 真心底牌";
            case CardColor.Gray: return "灰雾 · 情绪杂讯";
            default: return "消息";
        }
    }

    public static string GetRoleLabel(CardSequenceRole role)
    {
        switch (role)
        {
            case CardSequenceRole.Opener: return "起手";
            case CardSequenceRole.Finisher: return "收尾";
            case CardSequenceRole.Bridge: return "桥接";
            default: return string.Empty;
        }
    }
}
