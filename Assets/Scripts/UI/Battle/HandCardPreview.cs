using System.Collections.Generic;

/// <summary>
/// 把当前队列投影到单张手牌。已入队牌严格采用解算器返回的槽位；
/// 追加牌可能并入末包，必须回到该包起点判定，不能用整队落点。
/// </summary>
public readonly struct HandCardPreview
{
    public readonly int Distance, Barrier, Order;
    public readonly bool CanAfford;
    public readonly DistanceFitState Fit;
    public readonly MessageCardDynamicContext Effects;

    public HandCardPreview(SessionContext ctx, DraftQueuePreview queue, int handIndex)
    {
        MessageSO card = ctx.Hand[handIndex].Data;
        int packetCount = queue?.Packets.Count ?? 0;
        DraftPacketPreview tail = packetCount > 0 ? queue.Packets[packetCount - 1] : null;
        DraftSlotPreview slot = FindSlot(queue, handIndex);
        bool split = ctx.HasClueRule(ClueBattleRuleType.DisableAutoMergeForPacketBonus);
        bool absorb = ctx.HasClueRule(ClueBattleRuleType.AbsorbGrayNoise);
        bool canAppend = queue != null && queue.Slots.Count < DraftQueueResolver.MaxDraftSlots;
        bool joinsTail = !ctx.UsesFusion && slot == null && canAppend && tail != null &&
            DraftQueueResolver.ShouldMergeAdjacent(tail.Slots[tail.Slots.Count - 1].Message.Data, card, split, absorb);
        DraftPacketPreview packet = slot != null ? queue.Packets[slot.PacketIndex] : joinsTail ? tail : null;

        Order = slot != null ? slot.QueueSlotIndex + 1 : 0;
        Distance = packet?.DistanceBefore ?? queue?.PredictedDistance ?? ctx.CurrentDistance;
        Barrier = packet?.BarrierBefore ?? queue?.PredictedBarrierAfter ?? ctx.CurrentBarrier;
        // 合并回费发生在整条气泡结束后，不能提前借给并入同一条气泡的牌。
        int available = queue?.RemainingTokens ?? ctx.CurrentTokens;
        if (joinsTail && tail.IsMerged)
            available -= System.Math.Max(0, ctx.GetClueRuleTotalValue(ClueBattleRuleType.MergeTokenRefund));
        CanAfford = slot != null ? !slot.HasTokenDeficit : available >= card.tokenCost;
        Fit = slot?.FitState ?? card.EvaluateFit(Distance, ctx.MaxDistance, Barrier);
        bool shield = packet?.ShieldApplied ?? (tail != null && (tail.GrantsNextShield ||
            (tail.PrimaryColor == CardColor.Cool && ctx.GetClueRuleTotalValue(ClueBattleRuleType.CoolProtectsNext) > 0)));
        if (slot == null && shield && Fit == DistanceFitState.Backlash) Fit = DistanceFitState.Normal;

        var effects = new MessageCardDynamicContext { AbsorbGrayNoiseActive = absorb };
        if (Fit != DistanceFitState.Locked && (slot != null || canAppend))
        {
            effects.CanMergeWithDraftTail = joinsTail;
            effects.MergeBonusWillTrigger = joinsTail || (packet != null && packet.IsMerged);
            if (effects.MergeBonusWillTrigger)
            {
                AccumulateEffectDeltas(card.mergeBonusEffects, ref effects);
                // 第二张首次触发合并，整包奖励只记到它，追加第三、四张不重复。
                bool showPacketBonus = slot != null ? packet.Slots[1] == slot : !tail.IsMerged;
                if (showPacketBonus)
                {
                    effects.BonusBarrierDelta -= ctx.GetClueRuleTotalValue(ClueBattleRuleType.BonusBarrierPerMerge);
                    effects.BonusTokensDelta += ctx.GetClueRuleTotalValue(ClueBattleRuleType.MergeTokenRefund);
                }
                if (card.color == CardColor.Gray)
                    effects.BonusBarrierDelta -= ctx.GetClueRuleTotalValue(ClueBattleRuleType.AbsorbGrayNoise);
            }
            else if (split && card.color != CardColor.Rose && packet?.TriggeredComplete != true)
                effects.BonusBarrierDelta -= ctx.GetClueRuleTotalValue(ClueBattleRuleType.DisableAutoMergeForPacketBonus);

            bool first = (packet?.PacketIndex ?? packetCount) == 0;
            bool last = slot == null || packet == tail;
            effects.SequenceRoleWillTrigger = DraftQueueResolver.TriggersSequence(card, first, last);
            if (effects.SequenceRoleWillTrigger) AccumulateEffectDeltas(card.sequenceBonusEffects, ref effects);
        }
        if (ctx.FusionClue != null && Fit != DistanceFitState.Locked)
        {
            if (slot != null) effects.BonusBarrierDelta -= slot.ClueBarrierBonus;
            else if (canAppend && CanAfford)
            {
                int after = Barrier;
                var changes = card.GetEffectsFor(Fit);
                if (changes != null)
                    foreach (var change in changes)
                        if (change.type == SessionEffectType.ModifyBarrier)
                            after = System.Math.Max(0, after + change.amount);
                effects.BonusBarrierDelta -= FusionTurn.ClueBonus(ctx, queue, card, after);
            }
        }
        if (card.fusionRole == FusionRole.Empathy) effects.BonusDistanceDelta = ctx.EmpathyStep;
        Effects = effects;
    }

    private static DraftSlotPreview FindSlot(DraftQueuePreview queue, int handIndex)
    {
        if (queue == null) return null;
        for (int i = 0; i < queue.Slots.Count; i++)
            if (queue.Slots[i].HandIndex == handIndex) return queue.Slots[i];
        return null;
    }

    private static void AccumulateEffectDeltas(List<SessionEffect> effects, ref MessageCardDynamicContext dyn)
    {
        if (effects == null) return;
        for (int i = 0; i < effects.Count; i++)
        {
            SessionEffect eff = effects[i];
            if (eff == null) continue;
            switch (eff.type)
            {
                case SessionEffectType.ModifyBarrier: dyn.BonusBarrierDelta += eff.amount; break;
                case SessionEffectType.ModifyDistance: dyn.BonusDistanceDelta += eff.amount; break;
                case SessionEffectType.ModifyStability: dyn.BonusStabilityDelta += eff.amount; break;
                case SessionEffectType.ModifyTokens: dyn.BonusTokensDelta += eff.amount; break;
            }
        }
    }
}
