using System;

/// <summary>可自由组合的原子效果类型（消息与对方意图共用）</summary>
public enum SessionEffectType
{
    ModifyBarrier,          // 增减对方心防/隔阂（负=破防融化，正=筑起心防）
    ModifyStability,        // 增减对话连接稳定度（负=受损，正=修复）
    ModifyDistance,         // 相对调整心理距离（负=拉近，正=推远）
    SetDistanceToMax,       // 强制推到当前轨道最远格（适配任意 MaxDistance）
    DrawMessages,           // 从候选池额外抽取消息
    InjectMessageToDiscard, // 往弃牌/上下文池塞入指定 ID 消息（如情绪杂讯）
    ConsumeHandByCategory,  // 消耗手中指定颜色（兼容旧分类）的全部消息，按张数结算破防与拉近
    TriggerSessionComplete, // 达成条件发出核心草稿，完成本单元对话
    ModifyTokens,           // 增减本回合剩余 Token（正=回费/合并返费，负=额外消耗）
    ModifyNextTurnDraw,     // 下回合额外抽取消息张数
    GrantNextPacketShield   // 使本轮下一条气泡免疫越界反噬与路径反噬
}

[Serializable]
public class SessionEffect
{
    public SessionEffectType type;
    public int amount;
    public string targetMessageId;
    public MessageCategory targetCategory = MessageCategory.Noise;
    public CardColor targetColor = CardColor.Gray;
    public bool hasExplicitTargetColor;
    public int secondaryAmount; // ConsumeHandByCategory 时：每消耗 1 张的距离变动（如 -1）
    public int fallbackAmount;  // ConsumeHandByCategory 时：手里无可消耗消息的保底心防变动（如 -2）

    public CardColor ResolvedTargetColor => hasExplicitTargetColor
        ? targetColor
        : CardColorHelper.FromLegacyCategory(targetCategory);

    public SessionEffect() { }

    private SessionEffect(
        SessionEffectType type,
        int amount = 0,
        string targetMessageId = "",
        MessageCategory targetCategory = MessageCategory.Noise,
        int secondaryAmount = 0,
        int fallbackAmount = 0,
        CardColor? explicitColor = null)
    {
        this.type = type;
        this.amount = amount;
        this.targetMessageId = targetMessageId;
        this.targetCategory = targetCategory;
        this.hasExplicitTargetColor = explicitColor.HasValue;
        this.targetColor = explicitColor ?? CardColorHelper.FromLegacyCategory(targetCategory);
        this.secondaryAmount = secondaryAmount;
        this.fallbackAmount = fallbackAmount;
    }

    // —— 语义化快捷构造方法 ——
    public static SessionEffect ReduceBarrier(int value) => new SessionEffect(SessionEffectType.ModifyBarrier, -Math.Abs(value));
    public static SessionEffect RaiseBarrier(int value) => new SessionEffect(SessionEffectType.ModifyBarrier, Math.Abs(value));
    public static SessionEffect DamageStability(int value) => new SessionEffect(SessionEffectType.ModifyStability, -Math.Abs(value));
    public static SessionEffect RestoreStability(int value) => new SessionEffect(SessionEffectType.ModifyStability, Math.Abs(value));
    public static SessionEffect MoveDistance(int delta) => new SessionEffect(SessionEffectType.ModifyDistance, delta);
    public static SessionEffect PushToFarthest() => new SessionEffect(SessionEffectType.SetDistanceToMax);
    public static SessionEffect Draw(int count) => new SessionEffect(SessionEffectType.DrawMessages, count);
    public static SessionEffect GainTokens(int amount) => new SessionEffect(SessionEffectType.ModifyTokens, Math.Abs(amount));
    public static SessionEffect NextTurnDraw(int count) => new SessionEffect(SessionEffectType.ModifyNextTurnDraw, Math.Abs(count));
    public static SessionEffect ShieldNextPacket() => new SessionEffect(SessionEffectType.GrantNextPacketShield, 1);
    public static SessionEffect InjectToDiscard(string messageId, int count = 1) => new SessionEffect(SessionEffectType.InjectMessageToDiscard, count, messageId);
    public static SessionEffect ConsumeHandCategory(MessageCategory category, int barrierDeltaPerItem, int distanceDeltaPerItem, int fallbackBarrierDelta)
        => new SessionEffect(SessionEffectType.ConsumeHandByCategory, barrierDeltaPerItem, "", category, distanceDeltaPerItem, fallbackBarrierDelta);
    public static SessionEffect ConsumeHandColor(CardColor color, int barrierDeltaPerItem, int distanceDeltaPerItem, int fallbackBarrierDelta)
        => new SessionEffect(SessionEffectType.ConsumeHandByCategory, barrierDeltaPerItem, "", CardColorHelper.ToLegacyCategory(color), distanceDeltaPerItem, fallbackBarrierDelta, color);
    public static SessionEffect CompleteSession() => new SessionEffect(SessionEffectType.TriggerSessionComplete);
}
