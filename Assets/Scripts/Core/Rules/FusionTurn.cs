using System;
using System.Collections.Generic;

/// <summary>所有索引均指向发送前的手牌。预览不改变牌堆，整份计划合法后才按实体移牌。</summary>
public static class FusionTurn
{
    public static DraftQueuePreview Preview(SessionContext ctx, IReadOnlyList<int> queue,
        IReadOnlyList<int> drops, int? consume)
    {
        var p = new DraftQueuePreview {
            StartDistance = ctx.CurrentDistance, PredictedDistance = ctx.CurrentDistance,
            StartTokens = ctx.CurrentTokens, MaxTokens = ctx.MaxTokens, RemainingTokens = ctx.CurrentTokens,
            PredictedBarrierAfter = ctx.CurrentBarrier, DropCount = drops?.Count ?? 0
        };
        var used = new HashSet<int>();
        bool Take(int index) => index >= 0 && index < ctx.Hand.Count && used.Add(index);
        if (!ctx.CanPlan || queue == null || queue.Count > DraftQueueResolver.MaxDraftSlots ||
            Math.Abs((long)ctx.EmpathyStep) > 1)
        {
            p.PlanError = "当前无法执行该计划";
            return p;
        }
        bool listen = false;
        foreach (int index in queue)
        {
            if (!Take(index)) { p.PlanError = "有重复或无效的手牌"; return p; }
            var instance = ctx.Hand[index];
            var data = instance.Data;
            int d = p.PredictedDistance, b = p.PredictedBarrierAfter;
            var fit = data.EvaluateFit(d, ctx.MaxDistance, b);
            bool locked = fit == DistanceFitState.Locked || data.color == CardColor.Gray ||
                data.color == CardColor.Rose || (d == 0 && b == 0);
            p.HasLockedCard |= locked;
            if (locked) p.PlanError = "请移除锁定或已达零距后的牌";
            listen |= data.fusionRole == FusionRole.Listen;
            p.TotalTokenSpent += data.tokenCost;
            p.RemainingTokens -= data.tokenCost;
            int move = 0;
            var effects = data.GetEffectsFor(fit);
            if (!locked && effects != null)
                foreach (var effect in effects)
                {
                    if (effect.type == SessionEffectType.ModifyBarrier)
                        p.PredictedBarrierAfter = Math.Max(0, p.PredictedBarrierAfter + effect.amount);
                    if (effect.type == SessionEffectType.ModifyDistance) move += effect.amount;
                }
            if (data.fusionRole == FusionRole.Empathy) move = ctx.EmpathyStep;
            p.PredictedDistance = Math.Max(p.PredictedBarrierAfter == 0 ? 0 : ctx.MinLockedDistance,
                Math.Min(ctx.MaxDistance, d + move));
            int n = p.Slots.Count;
            var slot = new DraftSlotPreview { HandIndex = index, QueueSlotIndex = n, PacketIndex = n,
                Message = instance, FitState = fit, TokenCost = data.tokenCost, IsLocked = locked,
                From = d, To = p.PredictedDistance, RemainingTokensAfter = p.RemainingTokens,
                HasTokenDeficit = p.RemainingTokens < 0, DeficitAmount = Math.Max(0, -p.RemainingTokens) };
            var packet = new DraftPacketPreview { PacketIndex = n, PrimaryColor = data.color,
                DistanceBefore = d, DistanceAfter = slot.To, BarrierBefore = b,
                BarrierDelta = p.PredictedBarrierAfter - b, RemainingTokensAfterPacket = p.RemainingTokens };
            packet.Slots.Add(slot);
            p.Slots.Add(slot);
            p.Packets.Add(packet);
        }
        p.PredictedBarrierDelta = p.PredictedBarrierAfter - ctx.CurrentBarrier;
        p.WillTriggerComplete = p.PredictedBarrierAfter == 0 && p.PredictedDistance == 0;
        if (drops != null)
            foreach (int i in drops)
                if (!Take(i)) { p.PlanError = "同一张牌只能用于一项操作"; return p; }
        int dropCost = p.DropCount * ctx.DiscardTokenCost;
        p.TotalTokenSpent += dropCost;
        p.RemainingTokens -= dropCost;
        p.HasTokenDeficit = p.RemainingTokens < 0;
        p.NeedsConsumption = listen && used.Count < ctx.Hand.Count;
        if (ctx.MaxDiscardPerTurn > 0 && p.DropCount > ctx.MaxDiscardPerTurn)
            p.PlanError = $"本轮最多弃置 {ctx.MaxDiscardPerTurn} 张手牌";
        else if (consume.HasValue && (!p.NeedsConsumption || !Take(consume.Value)))
            p.PlanError = "消耗目标必须是剩余手牌";
        else if (p.NeedsConsumption && !consume.HasValue)
            p.PlanError = "倾听需要选择一张剩余手牌移出本场";
        if (p.HasTokenDeficit) p.PlanError = "发送和弃牌合计超过本轮费用";
        return p;
    }

    internal static DraftQueueCommitResult Commit(SessionContext ctx, IReadOnlyList<int> queue,
        IReadOnlyList<int> drops, int? consume)
    {
        var p = Preview(ctx, queue, drops, consume);
        if (!p.CanCommit) return new DraftQueueCommitResult { FailureReason = p.PlanError ?? "还没有选择手牌" };
        var hand = new List<MessageInstance>(ctx.Hand);
        var result = new DraftQueueCommitResult { Success = true, DistanceBefore = p.StartDistance,
            DistanceAfter = p.PredictedDistance, TotalBarrierDelta = p.PredictedBarrierDelta,
            ZeroBarrierJustUnlocked = ctx.CurrentBarrier > 0 && p.PredictedBarrierAfter == 0 };
        foreach (var packet in p.Packets)
        {
            var slot = packet.Slots[0];
            var card = slot.Message;
            ctx.RemoveInstanceFromHand(card);
            if (card.Data.exhaustOnSend || ctx.ExhaustSentCards)
                ctx.MoveToExhaust(card);
            else
                ctx.MoveToDiscard(card);
            ctx.AdjustBarrierRaw(packet.BarrierDelta);
            ctx.SetDistanceClamped(packet.DistanceAfter);
            var sent = new DraftPacketExecutionResult {
                PacketIndex = packet.PacketIndex, PrimaryColor = packet.PrimaryColor,
                CombinedAgentLine = card.GetAgentLine(),
                PartnerReplyLine = ctx.ResolvePartnerReply(card.Data, slot.FitState),
                HighlightFitState = slot.FitState,
                DistanceBefore = slot.From, DistanceAfter = slot.To, BarrierDelta = packet.BarrierDelta,
                Summary = $"【{card.DisplayName}】心防 {packet.BarrierDelta} · 距离 {slot.From}→{slot.To}"
            };
            sent.SentMessages.Add(card);
            result.PacketResults.Add(sent);
        }
        ctx.RecordDropCost(p.DropCount * ctx.DiscardTokenCost);
        ctx.SpendTokens(p.TotalTokenSpent);
        if (drops != null)
            foreach (int i in drops)
            {
                ctx.RemoveInstanceFromHand(hand[i]);
                ctx.MoveToDiscard(hand[i]);
            }
        if (consume.HasValue)
        {
            var card = hand[consume.Value];
            ctx.RemoveInstanceFromHand(card);
            ctx.MoveToExhaust(card);
        }
        result.Summary = $"发送 {queue.Count} 张 · 弃置 {p.DropCount} 张";
        if (result.PacketResults.Count > 0)
        {
            var last = result.PacketResults[result.PacketResults.Count - 1];
            if (p.DropCount > 0) last.Summary += $" · 弃置 {p.DropCount} 张";
            if (consume.HasValue) last.Summary += $" · 已移出「{hand[consume.Value].DisplayName}」";
            if (ctx.ReadyForTruth) last.Summary += " · 可以发送真心了";
        }
        return result;
    }
}
