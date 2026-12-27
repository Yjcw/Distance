using System;
using System.Collections.Generic;

/// <summary>
/// 开战前由外部上下文挂载系统注入的可选修正参数（缺省为 null，不影响基础战斗规则）：
/// 融合关带入所选解读的被动加成，经典关另可配置轮数消耗。
/// </summary>
public sealed class SessionContextModifier
{
    public int ContextTurnReduction;
    public int InitialBarrierReduction;
    public int BonusStability;
    public int InitialDistanceShift;
    public List<MessageSO> BonusMessages;
    public List<ActiveClueRule> ActiveRules;
}

/// <summary>
/// 单场对话会话的运行时数据与原子效果执行器：
/// 只管理数值、四堆消息流转、原子积木执行与无副作用预览，不负责状态跳转决策。
/// </summary>
public sealed class SessionContext
{
    public struct EffectBatchDelta
    {
        public int BarrierDelta;
        public int StabilityDelta;
        public int DistanceBefore;
        public int DistanceAfter;
        public int MessagesDrawn;
        public int InjectedCount;
        public int ConsumedCount;
        public bool TriggeredComplete;
    }

    private readonly List<MessageInstance> drawPile = new List<MessageInstance>();
    private readonly List<MessageInstance> hand = new List<MessageInstance>();
    private readonly List<MessageInstance> discardPile = new List<MessageInstance>();
    private readonly List<MessageInstance> exhaustPile = new List<MessageInstance>();
    private readonly List<ActiveClueRule> activeClueRules = new List<ActiveClueRule>();

    private Random rng;
    private int nextInstanceId = 1;

    // 仅在结算时收集，预览、回看和布局刷新都不产生移牌记录。
    internal int BattleGeneration { get; private set; }
    internal void RecordDropCost(int cost)
    {
        if (transfers != null) transfers.DropCost = cost;
    }
    internal CardTransfers OpeningTransfers { get; private set; }
    private CardTransfers transfers;
    internal CardTransfers BeginTransfers() => transfers = UsesFusion ? new CardTransfers(this) : null;
    internal void EndTransfers() => transfers = null;
    internal CardTransfers TakeOpeningTransfers()
    {
        var opening = OpeningTransfers;
        OpeningTransfers = null;
        return opening;
    }

    public const int HandLimit = 5;
    public const int TurnLimit = 10;
    public bool UsesFusion { get; private set; }
    private bool discoveryDrawn;
    internal int LastListenTurn { get; set; }
    public int NoiseIndex => UsesFusion && CurrentBarrier > 0 && CurrentContextTurn < MaxContextTurns &&
        CaseConfig.noiseTurns != null ? Array.IndexOf(CaseConfig.noiseTurns, CurrentContextTurn) : -1;

    internal void ResolveNoise(PartnerTurnResult turn)
    {
        int index = NoiseIndex;
        if (index < 0) return;
        var card = CaseConfig.FindExtraMessage(CaseConfig.noiseMessageId);
        if (!card || card.color != CardColor.Gray) return;
        if (LastListenTurn == CurrentContextTurn)
        {
            turn.Summary = $"你认真听完了，这轮没有产生「{card.displayName}」。";
            return;
        }
        if (CaseConfig.noiseReplies != null && index < CaseConfig.noiseReplies.Length)
            turn.ExtraReply = CaseConfig.noiseReplies[index];
        var instance = CreateMessageInstance(card, index);
        drawPile.Add(instance);
        transfers?.Add(CardTransfers.Kind.Inject, instance);
        turn.InjectedCount++;
        turn.Summary = $"「{card.displayName}」加入待抽牌顶 · 弃置或用倾听消耗即可移出";
    }
    public bool ReadyForTruth => UsesFusion && Outcome == SessionOutcome.Ongoing && CurrentBarrier == 0 && CurrentDistance == 0;
    public bool CanPlan => UsesFusion && Outcome == SessionOutcome.Ongoing && !ReadyForTruth && CurrentContextTurn > 0;
    public int EmpathyStep { get; set; }
    public int LiveCards => hand.Count + drawPile.Count + discardPile.Count;

    public MessageSO PreviewFusion(int first, int second)
    {
        if (!CanPlan || first == second || first < 0 || second < 0 ||
            first >= hand.Count || second >= hand.Count) return null;
        var a = hand[first].Data.fusionRole;
        var b = hand[second].Data.fusionRole;
        if ((a != FusionRole.Express && a != FusionRole.Space) ||
            (b != FusionRole.Express && b != FusionRole.Space)) return null;
        return CaseConfig.FusionCard(a != b ? FusionRole.Empathy :
            a == FusionRole.Space ? FusionRole.Listen : FusionRole.Confide);
    }

    public MessageInstance CreateMessageInstance(MessageSO data, int variantIndex = 0)
    {
        string[] overrideLines = CaseConfig != null && data != null
            ? CaseConfig.GetCardDialogueOverride(data.id)?.agentLines
            : null;
        return new MessageInstance(nextInstanceId++, data, variantIndex, overrideLines);
    }

    public string ResolvePartnerReply(MessageSO data, DistanceFitState fit)
    {
        if (data == null) return null;
        if (CaseConfig != null)
            return CaseConfig.ResolvePartnerReply(data, fit);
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

    public bool TryFuse(int first, int second)
    {
        var result = PreviewFusion(first, second);
        if (result == null) return false;
        transfers?.Add(CardTransfers.Kind.Fuse, hand[Math.Min(first, second)]);
        transfers?.Add(CardTransfers.Kind.Fuse, hand[Math.Max(first, second)]);
        hand.RemoveAt(Math.Max(first, second));
        hand[Math.Min(first, second)] = CreateMessageInstance(result, nextInstanceId);
        return true;
    }

    public SessionCaseSO CaseConfig { get; private set; }
    public int CurrentBarrier { get; private set; }
    public int MaxBarrier => CaseConfig != null ? CaseConfig.maxBarrier : 30;
    public int CurrentStability { get; private set; }
    private int bonusStabilityModifier;
    public int MaxStability => CaseConfig != null ? Math.Max(1, CaseConfig.maxStability + bonusStabilityModifier) : 15;
    public int CurrentDistance { get; private set; }
    public int MaxDistance => CaseConfig != null ? CaseConfig.maxDistance : 4;
    public int MinLockedDistance => CaseConfig != null ? CaseConfig.minLockedDistance : 1;
    public bool ZeroDistanceUnlocked => CurrentBarrier <= 0;

    public int CurrentTokens { get; private set; }
    public int MaxTokens => CaseConfig != null && CaseConfig.tokensPerTurn > 0 ? CaseConfig.tokensPerTurn : 3;
    public int EffectiveHandLimit => CaseConfig != null ? Math.Max(0, CaseConfig.handLimit) : HandLimit;
    public int HandDrawCount => CaseConfig != null ? Math.Max(1, CaseConfig.handDrawCount) : HandLimit;
    public bool DiscardHandOnEndTurn => CaseConfig != null ? CaseConfig.EffectiveDiscardHandOnEndTurn : !UsesFusion;
    public bool RefillHandToLimit => CaseConfig != null ? CaseConfig.EffectiveRefillToLimit : UsesFusion;
    public int DiscardTokenCost => CaseConfig != null ? Math.Max(0, CaseConfig.discardTokenCost) : 1;
    // 同时只带一个解读。一次成功提交会结束本轮，预览、撤回、融合和跳过均不扣次数。
    public const int ClueUseLimit = 3;
    public int ClueUses { get; private set; }
    internal ActiveClueRule FusionClue => UsesFusion && activeClueRules.Count > 0 ? activeClueRules[0] : null;
    internal void SpendClueUse() => ClueUses++;
    public int FirstDropSaving => ClueUses < ClueUseLimit && FusionClue?.ruleType == ClueBattleRuleType.DiscardDiscount
        ? Math.Min(DiscardTokenCost, Math.Max(0, FusionClue.ruleValue)) : 0;
    public int NextDropCost(int marked) => DiscardTokenCost - (marked == 0 ? FirstDropSaving : 0);
    public int MaxDiscardPerTurn => CaseConfig != null ? Math.Max(0, CaseConfig.maxDiscardPerTurn) : 0;
    public bool ExhaustSentCards => CaseConfig != null && CaseConfig.exhaustSentCards;
    public int PendingNextTurnBonusDraw { get; private set; }
    public int CurrentContextTurn { get; private set; }
    public int BaseMaxContextTurns => CaseConfig != null ? CaseConfig.maxContextTurns : (UsesFusion ? TurnLimit : 0);
    public int ContextTurnReduction { get; private set; }
    public int MaxContextTurns
    {
        get
        {
            int baseTurns = BaseMaxContextTurns;
            if (baseTurns <= 0) return 0;
            if (UsesFusion) return baseTurns + Math.Max(0, GetClueRuleTotalValue(ClueBattleRuleType.ExtraContextTurn));
            return Math.Max(1, baseTurns - ContextTurnReduction);
        }
    }
    public int IntentCursor { get; private set; }

    public SessionOutcome Outcome { get; internal set; } = SessionOutcome.Ongoing;
    public SessionFailReason FailReason { get; internal set; } = SessionFailReason.None;
    public PartnerTurnResult LastPartnerTurnResult { get; internal set; }

    public IReadOnlyList<MessageInstance> DrawPile => drawPile;
    public IReadOnlyList<MessageInstance> Hand => hand;
    public IReadOnlyList<MessageInstance> DiscardPile => discardPile;
    public IReadOnlyList<MessageInstance> ExhaustPile => exhaustPile;
    public IReadOnlyList<ActiveClueRule> ActiveClueRules => activeClueRules;

    public PartnerIntentSO CurrentIntent
    {
        get
        {
            if (UsesFusion || CaseConfig == null || CaseConfig.intentLoop == null || CaseConfig.intentLoop.Count == 0)
                return null;
            return CaseConfig.intentLoop[IntentCursor % CaseConfig.intentLoop.Count];
        }
    }

    public void Initialize(SessionCaseSO caseConfig, int? seed = null, SessionContextModifier modifier = null)
    {
        CaseConfig = caseConfig ?? throw new ArgumentNullException(nameof(caseConfig));
        UsesFusion = caseConfig.UsesFusion;
        BattleGeneration++;
        OpeningTransfers = transfers = null;
        discoveryDrawn = false;
        LastListenTurn = -1;
        EmpathyStep = 0;
        ClueUses = 0;
        if (caseConfig.isTrainingStage) modifier = null;
        rng = seed.HasValue ? new Random(seed.Value) : new Random();
        nextInstanceId = 1;

        drawPile.Clear();
        hand.Clear();
        discardPile.Clear();
        exhaustPile.Clear();
        activeClueRules.Clear();
        PendingNextTurnBonusDraw = 0;

        ContextTurnReduction = modifier != null ? Math.Max(0, modifier.ContextTurnReduction) : 0;
        int barrierReduction = modifier != null ? Math.Max(0, modifier.InitialBarrierReduction) : 0;
        bonusStabilityModifier = modifier != null ? modifier.BonusStability : 0;
        int distanceShift = modifier != null ? modifier.InitialDistanceShift : 0;

        if (modifier != null && modifier.ActiveRules != null)
        {
            for (int i = 0; i < modifier.ActiveRules.Count; i++)
            {
                if (modifier.ActiveRules[i] != null && modifier.ActiveRules[i].ruleType != ClueBattleRuleType.None)
                    activeClueRules.Add(modifier.ActiveRules[i]);
            }
        }

        CurrentBarrier = Math.Max(0, caseConfig.maxBarrier - barrierReduction);
        CurrentStability = MaxStability;
        CurrentDistance = ClampDistance(caseConfig.initialDistance + distanceShift);
        CurrentTokens = MaxTokens;
        CurrentContextTurn = 0;
        IntentCursor = 0;
        Outcome = SessionOutcome.Ongoing;
        FailReason = SessionFailReason.None;
        LastPartnerTurnResult = null;

        if (caseConfig.starterHand != null)
        {
            for (int i = 0; i < caseConfig.starterHand.Count; i++)
            {
                MessageDeckEntry entry = caseConfig.starterHand[i];
                if (entry.message == null || entry.count <= 0) continue;
                for (int copy = 0; copy < entry.count; copy++)
                    hand.Add(CreateMessageInstance(entry.message, copy));
            }
        }

        if (caseConfig.starterMessages != null)
        {
            for (int i = 0; i < caseConfig.starterMessages.Count; i++)
            {
                MessageDeckEntry entry = caseConfig.starterMessages[i];
                if (entry.message == null || entry.count <= 0) continue;
                for (int copy = 0; copy < entry.count; copy++)
                    drawPile.Add(CreateMessageInstance(entry.message, copy));
            }
        }

        if (caseConfig.starterDiscard != null)
        {
            for (int i = 0; i < caseConfig.starterDiscard.Count; i++)
            {
                MessageDeckEntry entry = caseConfig.starterDiscard[i];
                if (entry.message == null || entry.count <= 0) continue;
                for (int copy = 0; copy < entry.count; copy++)
                    discardPile.Add(CreateMessageInstance(entry.message, copy));
            }
        }

        if (caseConfig.starterExhaust != null)
        {
            for (int i = 0; i < caseConfig.starterExhaust.Count; i++)
            {
                MessageDeckEntry entry = caseConfig.starterExhaust[i];
                if (entry.message == null || entry.count <= 0) continue;
                for (int copy = 0; copy < entry.count; copy++)
                    exhaustPile.Add(CreateMessageInstance(entry.message, copy));
            }
        }

        if (modifier != null && modifier.BonusMessages != null)
        {
            for (int i = 0; i < modifier.BonusMessages.Count; i++)
            {
                MessageSO bonus = modifier.BonusMessages[i];
                if (bonus != null)
                    drawPile.Add(CreateMessageInstance(bonus, i));
            }
        }

        Shuffle(drawPile);
        OpeningTransfers = BeginTransfers();
        if (OpeningTransfers != null)
            foreach (var card in hand) OpeningTransfers.Add(CardTransfers.Kind.Starter, card);
    }

    public int ClampDistance(int rawDistance)
    {
        int minAllowed = ZeroDistanceUnlocked ? 0 : MinLockedDistance;
        return Math.Max(minAllowed, Math.Min(MaxDistance, rawDistance));
    }

    public bool HasExceededContextLimitBeforeNextTurn()
    {
        return MaxContextTurns > 0 && CurrentContextTurn >= MaxContextTurns;
    }

    public void IncrementContextTurn() => CurrentContextTurn++;

    public void RefreshTokens() => CurrentTokens = MaxTokens;

    public void SpendTokens(int cost) => CurrentTokens = Math.Max(0, CurrentTokens - Math.Max(0, cost));

    public void ModifyTokens(int delta) => CurrentTokens = Math.Max(0, CurrentTokens + delta);

    public void SetTokens(int tokens) => CurrentTokens = Math.Max(0, tokens);

    public void AddNextTurnBonusDraw(int amount)
    {
        if (amount > 0) PendingNextTurnBonusDraw += amount;
    }

    public int ConsumePendingNextTurnBonusDraw()
    {
        int bonus = PendingNextTurnBonusDraw;
        PendingNextTurnBonusDraw = 0;
        return bonus;
    }

    public void AdjustBarrierRaw(int delta)
    {
        CurrentBarrier = Math.Max(0, Math.Min(MaxBarrier, CurrentBarrier + delta));
    }

    public void AdjustStabilityRaw(int delta)
    {
        if (!UsesFusion) CurrentStability = Math.Max(0, Math.Min(MaxStability, CurrentStability + delta));
    }

    public void SetDistanceClamped(int rawDistance)
    {
        CurrentDistance = ClampDistance(rawDistance);
    }

    public bool RemoveInstanceFromHand(MessageInstance instance)
    {
        if (instance == null) return false;
        return hand.Remove(instance);
    }

    public int InjectExtraMessagesToDiscard(string messageId, int count)
    {
        MessageSO extra = CaseConfig != null ? CaseConfig.FindExtraMessage(messageId) : null;
        if (extra == null) return 0;
        int injectCount = Math.Max(1, count);
        for (int n = 0; n < injectCount; n++)
            discardPile.Add(CreateMessageInstance(extra, n));
        return injectCount;
    }

    public bool HasClueRule(ClueBattleRuleType ruleType)
    {
        for (int i = 0; i < activeClueRules.Count; i++)
        {
            if (activeClueRules[i] != null && activeClueRules[i].ruleType == ruleType)
                return true;
        }
        return false;
    }

    public int GetClueRuleTotalValue(ClueBattleRuleType ruleType)
    {
        int total = 0;
        for (int i = 0; i < activeClueRules.Count; i++)
        {
            if (activeClueRules[i] != null && activeClueRules[i].ruleType == ruleType)
                total += activeClueRules[i].ruleValue;
        }
        return total;
    }

    public bool TryGetPartnerTrait(PartnerTraitType traitType, out PartnerBattleTrait trait)
    {
        trait = CaseConfig != null ? CaseConfig.FindTrait(traitType) : null;
        return trait != null;
    }

    /// <summary>检查当前局是否激活了指定类型的上下文解读被动规则</summary>
    public bool HasActiveClueRule(ClueBattleRuleType ruleType)
    {
        for (int i = 0; i < activeClueRules.Count; i++)
        {
            if (activeClueRules[i] != null && activeClueRules[i].ruleType == ruleType)
                return true;
        }
        return false;
    }

    /// <summary>生成当前对战对手的性格特质 Buff 胶囊数据（供 StatusIntentBanner 内嵌展示）</summary>
    public List<BattleBuffDescriptor> BuildPartnerBuffDescriptors()
    {
        List<BattleBuffDescriptor> list = new List<BattleBuffDescriptor>();
        if (UsesFusion || CaseConfig == null || CaseConfig.battleTraits == null) return list;

        for (int i = 0; i < CaseConfig.battleTraits.Count; i++)
        {
            PartnerBattleTrait t = CaseConfig.battleTraits[i];
            if (t == null || t.type == PartnerTraitType.None) continue;

            BattleBuffIconType iconType = t.type == PartnerTraitType.AntiSpam ? BattleBuffIconType.AntiSpam
                : (t.type == PartnerTraitType.AntiEssay ? BattleBuffIconType.AntiEssay : BattleBuffIconType.PathMine);
            string name = string.IsNullOrWhiteSpace(t.displayName) ? t.type.ToString() : t.displayName.Trim();

            list.Add(new BattleBuffDescriptor
            {
                Id = $"trait_{t.type}_{i}",
                BadgeText = name,
                Title = name,
                Description = string.IsNullOrWhiteSpace(t.description) ? "对手性格特质" : t.description.Trim(),
                Source = BattleBuffSource.PartnerTrait,
                IconType = iconType,
                AccentColor = CardColor.Rose,
                IsWarningStyle = true
            });
        }

        return list;
    }

    /// <summary>生成当前我方 Agent 已激活的上下文解读模组与当轮语境 Buff 胶囊数据</summary>
    public List<BattleBuffDescriptor> BuildAgentBuffDescriptors(DraftQueuePreview preview = null)
    {
        List<BattleBuffDescriptor> list = new List<BattleBuffDescriptor>();
        for (int i = 0; i < activeClueRules.Count; i++)
        {
            ActiveClueRule rule = activeClueRules[i];
            if (rule == null || rule.ruleType == ClueBattleRuleType.None) continue;

            BattleBuffIconType iconType = ResolveClueRuleIconType(rule.ruleType);
            string badge = string.IsNullOrWhiteSpace(rule.badgeName) ? rule.ruleType.ToString() : rule.badgeName.Trim();

            string badgeText = badge;
            if (UsesFusion)
            {
                if (rule.ruleType == ClueBattleRuleType.ExtraContextTurn) badgeText += $" +{rule.ruleValue}轮";
                else if (ClueUses >= ClueUseLimit) badgeText += " · 已用完";
                else if (preview != null && preview.ClueSlot >= 0)
                    badgeText += $" · 第{preview.ClueSlot+1}句 −{preview.Slots[preview.ClueSlot].ClueBarrierBonus}";
                else if (preview != null && preview.DropSaving > 0) badgeText += $" · 省{preview.DropSaving}费";
                else badgeText += $" · 余{ClueUseLimit-ClueUses}次";
            }
            list.Add(new BattleBuffDescriptor
            {
                Id = $"clue_{rule.clueId}_{rule.interpretationId}",
                BadgeText = badgeText,
                Title = string.IsNullOrWhiteSpace(rule.sourceLabel) ? badge : $"{badge} · {rule.sourceLabel}",
                Description = string.IsNullOrWhiteSpace(rule.description) ? "外部上下文解读生效中" : rule.description.Trim(),
                Source = BattleBuffSource.ContextClue,
                IconType = iconType,
                AccentColor = rule.color,
                IsWarningStyle = false
            });
        }

        if (PendingNextTurnBonusDraw > 0)
        {
            list.Add(new BattleBuffDescriptor
            {
                Id = "turn_next_draw",
                BadgeText = $"下轮抽+{PendingNextTurnBonusDraw}",
                Title = "收尾延续 · 下轮过牌",
                Description = $"下一轮开始时将额外抽取 {PendingNextTurnBonusDraw} 张话术卡。",
                Source = BattleBuffSource.TurnContext,
                IconType = BattleBuffIconType.DrawSpark,
                AccentColor = CardColor.Cool,
                IsWarningStyle = false
            });
        }

        if (preview != null && preview.SkippedDangerTiles.Count > 0)
        {
            string tiles = string.Join("/", preview.SkippedDangerTiles);
            list.Add(new BattleBuffDescriptor
            {
                Id = "preview_skip_danger",
                BadgeText = $"跨过{tiles}格",
                Title = "合并位移避雷",
                Description = $"当前草稿队列将直接跨过危险格 {tiles}，免受路径反噬！",
                Source = BattleBuffSource.TurnContext,
                IconType = BattleBuffIconType.SkipCheck,
                AccentColor = CardColor.Cool,
                IsWarningStyle = false
            });
        }

        return list;
    }

    private static BattleBuffIconType ResolveClueRuleIconType(ClueBattleRuleType ruleType)
    {
        switch (ruleType)
        {
            case ClueBattleRuleType.DiscardDiscount: return BattleBuffIconType.TokenRefund;
            case ClueBattleRuleType.SpeakAfterSpace: return BattleBuffIconType.MergeBonus;
            case ClueBattleRuleType.ListenBonus:
            case ClueBattleRuleType.OpenWithSpace: return BattleBuffIconType.ShieldLeaf;
            case ClueBattleRuleType.BonusBarrierPerMerge: return BattleBuffIconType.MergeBonus;
            case ClueBattleRuleType.CoolProtectsNext: return BattleBuffIconType.ShieldLeaf;
            case ClueBattleRuleType.DisableAutoMergeForPacketBonus: return BattleBuffIconType.MultiBubble;
            case ClueBattleRuleType.AbsorbGrayNoise: return BattleBuffIconType.AbsorbNoise;
            case ClueBattleRuleType.MergeTokenRefund: return BattleBuffIconType.TokenRefund;
            case ClueBattleRuleType.OpenerDrawBonus: return BattleBuffIconType.DrawSpark;
            default: return BattleBuffIconType.DrawSpark;
        }
    }

    public void AdvanceIntentCursor()
    {
        if (CaseConfig == null || CaseConfig.intentLoop == null || CaseConfig.intentLoop.Count == 0) return;
        IntentCursor = (IntentCursor + 1) % CaseConfig.intentLoop.Count;
    }

    public MessageInstance RemoveFromHand(int handIndex)
    {
        if (handIndex < 0 || handIndex >= hand.Count) return null;
        MessageInstance item = hand[handIndex];
        hand.RemoveAt(handIndex);
        return item;
    }

    public void MoveToDiscard(MessageInstance item)
    {
        if (item == null) return;
        discardPile.Add(item);
        transfers?.Add(CardTransfers.Kind.Discard, item);
    }

    public void MoveToExhaust(MessageInstance item)
    {
        if (item == null) return;
        exhaustPile.Add(item);
        transfers?.Add(CardTransfers.Kind.Exhaust, item);
    }

    public void DiscardAllHand()
    {
        for (int i = 0; i < hand.Count; i++)
        {
            MoveToDiscard(hand[i]);
        }
        hand.Clear();
    }

    public int DrawMessages(int count)
    {
        if (EffectiveHandLimit > 0)
            count = Math.Min(count, Math.Max(0, EffectiveHandLimit - hand.Count));
        int drawn = 0;
        // 探索所得的话术占一次正常补牌名额。满手时顺延，不抽走原牌库中的牌。
        if (count > 0 && !discoveryDrawn && CaseConfig.discoveryTurn > 0 &&
            CurrentContextTurn >= CaseConfig.discoveryTurn && StoryProgress.Allows(CaseConfig.discoveryKey))
        {
            var bonus = CaseConfig.FindExtraMessage(CaseConfig.discoveryMessageId);
            if (bonus != null)
            {
                var found = CreateMessageInstance(bonus);
                hand.Add(found);
                transfers?.Add(CardTransfers.Kind.Discover, found);
                discoveryDrawn = true;
                drawn++;
            }
        }
        for (int i = drawn; i < count; i++)
        {
            if (drawPile.Count == 0)
            {
                if (discardPile.Count == 0) break;
                transfers?.Add(CardTransfers.Kind.Recycle, null, discardPile.Count);
                drawPile.AddRange(discardPile);
                discardPile.Clear();
                Shuffle(drawPile);
            }

            int lastIdx = drawPile.Count - 1;
            MessageInstance next = drawPile[lastIdx];
            drawPile.RemoveAt(lastIdx);
            hand.Add(next);
            transfers?.Add(CardTransfers.Kind.Draw, next);
            drawn++;
        }
        if (transfers == OpeningTransfers) EndTransfers();
        return drawn;
    }

    /// <summary>心防归零后，将所有已满足条件且标记自动检索的核心草稿从抽/弃牌堆检索上手</summary>
    public int TryRetrieveReadyCoreDrafts()
    {
        if (UsesFusion || !ZeroDistanceUnlocked) return 0;

        int retrieved = 0;
        retrieved += RetrieveFromPile(drawPile);
        retrieved += RetrieveFromPile(discardPile);
        return retrieved;
    }

    private int RetrieveFromPile(List<MessageInstance> pile)
    {
        int count = 0;
        for (int i = pile.Count - 1; i >= 0; i--)
        {
            MessageInstance item = pile[i];
            if (item?.Data != null
                && item.Data.autoRetrieveWhenReady
                && item.Data.playableZone.Matches(CurrentDistance, MaxDistance))
            {
                pile.RemoveAt(i);
                hand.Add(item);
                count++;
            }
        }
        return count;
    }

    /// <summary>
    /// 按规则执行一组原子效果：先结算心防与消耗转化，再结算距离位移，
    /// 确保在距离 1 击碎最后一点心防时能够顺滑一步踏入距离 0。
    /// </summary>
    public EffectBatchDelta ExecuteEffects(IReadOnlyList<SessionEffect> effects)
    {
        EffectBatchDelta delta = new EffectBatchDelta
        {
            DistanceBefore = CurrentDistance,
            DistanceAfter = CurrentDistance
        };

        if (effects == null || effects.Count == 0) return delta;

        int barrierBefore = CurrentBarrier;
        int stabilityBefore = CurrentStability;
        int pendingDistanceDelta = 0;
        bool pendingPushToMax = false;
        int pendingDraws = 0;

        for (int i = 0; i < effects.Count; i++)
        {
            SessionEffect eff = effects[i];
            if (eff == null) continue;

            switch (eff.type)
            {
                case SessionEffectType.ModifyBarrier:
                    CurrentBarrier = Math.Max(0, Math.Min(MaxBarrier, CurrentBarrier + eff.amount));
                    break;

                case SessionEffectType.ModifyStability:
                    AdjustStabilityRaw(eff.amount);
                    break;

                case SessionEffectType.ModifyDistance:
                    pendingDistanceDelta += eff.amount;
                    break;

                case SessionEffectType.SetDistanceToMax:
                    pendingPushToMax = true;
                    break;

                case SessionEffectType.DrawMessages:
                    pendingDraws += Math.Max(0, eff.amount);
                    break;

                case SessionEffectType.InjectMessageToDiscard:
                    MessageSO extra = CaseConfig != null ? CaseConfig.FindExtraMessage(eff.targetMessageId) : null;
                    if (extra != null)
                    {
                        int injectCount = Math.Max(1, eff.amount);
                        for (int n = 0; n < injectCount; n++)
                        {
                            discardPile.Add(CreateMessageInstance(extra, delta.InjectedCount));
                            delta.InjectedCount++;
                        }
                    }
                    break;

                case SessionEffectType.ConsumeHandByCategory:
                    int consumed = ConsumeHandByColor(eff.ResolvedTargetColor);
                    delta.ConsumedCount += consumed;
                    if (consumed > 0)
                    {
                        CurrentBarrier = Math.Max(0, Math.Min(MaxBarrier, CurrentBarrier + consumed * eff.amount));
                        pendingDistanceDelta += consumed * eff.secondaryAmount;
                    }
                    else if (eff.fallbackAmount != 0)
                    {
                        CurrentBarrier = Math.Max(0, Math.Min(MaxBarrier, CurrentBarrier + eff.fallbackAmount));
                    }
                    break;

                case SessionEffectType.ModifyTokens:
                    ModifyTokens(eff.amount);
                    break;

                case SessionEffectType.ModifyNextTurnDraw:
                    AddNextTurnBonusDraw(eff.amount);
                    break;

                case SessionEffectType.TriggerSessionComplete:
                    delta.TriggeredComplete = true;
                    break;
            }
        }

        // 心防更新后再结算距离（破防瞬间即可一步进入 0 格）
        if (pendingPushToMax)
        {
            CurrentDistance = ClampDistance(MaxDistance);
        }
        else if (pendingDistanceDelta != 0)
        {
            CurrentDistance = ClampDistance(CurrentDistance + pendingDistanceDelta);
        }

        if (pendingDraws > 0)
        {
            delta.MessagesDrawn = DrawMessages(pendingDraws);
        }

        delta.BarrierDelta = CurrentBarrier - barrierBefore;
        delta.StabilityDelta = CurrentStability - stabilityBefore;
        delta.DistanceAfter = CurrentDistance;
        return delta;
    }

    /// <summary>无副作用预览某张手牌的契合度与预计落点</summary>
    public MessagePreview PreviewMessage(int handIndex)
    {
        if (handIndex < 0 || handIndex >= hand.Count || hand[handIndex]?.Data == null)
            return null;

        MessageSO data = hand[handIndex].Data;
        if (UsesFusion && CanPlan)
        {
            var plan = FusionTurn.Preview(this, new[] { handIndex }, null, null);
            return new MessagePreview {
                CanSend = plan.CanCommit, CanAfford = !plan.HasTokenDeficit,
                FitState = plan.Slots.Count > 0 ? plan.Slots[0].FitState : DistanceFitState.Locked,
                PredictedDistance = plan.PredictedDistance, PredictedBarrierDelta = plan.PredictedBarrierDelta,
                PredictedDistanceIsDanger = CurrentIntent != null && CurrentIntent.IsDanger(plan.PredictedDistance, MaxDistance)
            };
        }
        DistanceFitState fit = data.EvaluateFit(CurrentDistance, MaxDistance, CurrentBarrier);
        bool canAfford = CurrentTokens >= data.tokenCost;
        bool canSend = fit != DistanceFitState.Locked && canAfford && (!UsesFusion || CanPlan);

        int simBarrier = CurrentBarrier;
        int distDelta = 0;
        bool pushToMax = false;

        List<SessionEffect> effects = data.GetEffectsFor(fit);
        if (effects != null)
        {
            for (int i = 0; i < effects.Count; i++)
            {
                SessionEffect eff = effects[i];
                if (eff == null) continue;

                switch (eff.type)
                {
                    case SessionEffectType.ModifyBarrier:
                        simBarrier = Math.Max(0, Math.Min(MaxBarrier, simBarrier + eff.amount));
                        break;
                    case SessionEffectType.ModifyDistance:
                        distDelta += eff.amount;
                        break;
                    case SessionEffectType.SetDistanceToMax:
                        pushToMax = true;
                        break;
                    case SessionEffectType.ConsumeHandByCategory:
                        int matchCount = CountOtherHandByColor(handIndex, eff.ResolvedTargetColor);
                        if (matchCount > 0)
                        {
                            simBarrier = Math.Max(0, Math.Min(MaxBarrier, simBarrier + matchCount * eff.amount));
                            distDelta += matchCount * eff.secondaryAmount;
                        }
                        else if (eff.fallbackAmount != 0)
                        {
                            simBarrier = Math.Max(0, Math.Min(MaxBarrier, simBarrier + eff.fallbackAmount));
                        }
                        break;
                }
            }
        }

        int minAllowed = simBarrier <= 0 ? 0 : MinLockedDistance;
        int predictedDist = pushToMax
            ? MaxDistance
            : Math.Max(minAllowed, Math.Min(MaxDistance, CurrentDistance + distDelta));

        PartnerIntentSO intent = CurrentIntent;
        bool isDanger = intent != null && intent.IsDanger(predictedDist, MaxDistance);

        if (UsesFusion && data.fusionRole == FusionRole.Empathy) predictedDist = Math.Max(minAllowed, Math.Min(MaxDistance, CurrentDistance + EmpathyStep));
        return new MessagePreview
        {
            CanSend = canSend,
            CanAfford = canAfford,
            FitState = fit,
            PredictedDistance = predictedDist,
            PredictedBarrierDelta = simBarrier - CurrentBarrier,
            PredictedDistanceIsDanger = isDanger
        };
    }

    public int ConsumeHandByColor(CardColor color)
    {
        int count = 0;
        for (int i = hand.Count - 1; i >= 0; i--)
        {
            if (hand[i]?.Data != null && hand[i].Data.color == color)
            {
                exhaustPile.Add(hand[i]);
                hand.RemoveAt(i);
                count++;
            }
        }
        return count;
    }

    private int CountOtherHandByColor(int excludeHandIndex, CardColor color)
    {
        int count = 0;
        for (int i = 0; i < hand.Count; i++)
        {
            if (i == excludeHandIndex) continue;
            if (hand[i]?.Data != null && hand[i].Data.color == color)
                count++;
        }
        return count;
    }

    private void Shuffle(List<MessageInstance> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            MessageInstance tmp = list[i];
            list[i] = list[j];
            list[j] = tmp;
        }
    }
}
