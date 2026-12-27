using System;
using System.Collections.Generic;

/// <summary>Agent 操作轮状态：处理上下文计数、刷新 Token、抽牌、发消息与结束本轮</summary>
public sealed class AgentTurnState : ISessionState
{
    public SessionPhase Phase => SessionPhase.AgentTurn;

    public void Enter(SessionStateMachine machine)
    {
        SessionContext ctx = machine.Context;

        // 进入新一轮前先检查上下文窗口是否已达上限
        if (ctx.HasExceededContextLimitBeforeNextTurn())
        {
            machine.TransitionTo(new SessionEndedState(SessionOutcome.Failed, SessionFailReason.ContextOverflow));
            return;
        }

        ctx.IncrementContextTurn();
        ctx.RefreshTokens();
        int bonusDraw = ctx.ConsumePendingNextTurnBonusDraw();
        if (ctx.UsesFusion)
            ctx.EmpathyStep = 0;

        if (ctx.RefillHandToLimit)
        {
            int targetHand = ctx.EffectiveHandLimit > 0 ? ctx.EffectiveHandLimit : ctx.HandDrawCount;
            ctx.DrawMessages(Math.Max(0, targetHand - ctx.Hand.Count) + bonusDraw);
        }
        else
        {
            ctx.DrawMessages(ctx.HandDrawCount + bonusDraw);
        }

        if (!ctx.UsesFusion)
            ctx.TryRetrieveReadyCoreDrafts();
    }

    public void Exit(SessionStateMachine machine)
    {
        // 离开操作轮时不强制清手牌，由主动结束轮次决定（方便未来扩展暂停/演出态）
    }

    public SendMessageResult HandleSendMessage(SessionStateMachine machine, int handIndex)
    {
        SessionContext ctx = machine.Context;

        if (ctx.UsesFusion)
        {
            var sent = machine.CommitPlan(new[] { handIndex }, null, null);
            if (!sent.Success) return Fail(sent.FailureReason);
            var packet = sent.PacketResults[0];
            return new SendMessageResult { Success = true, SentMessage = packet.SentMessages[0],
                FitState = packet.HighlightFitState, DistanceBefore = packet.DistanceBefore,
                DistanceAfter = packet.DistanceAfter, BarrierDelta = packet.BarrierDelta, Summary = packet.Summary };
        }
        if (handIndex < 0 || handIndex >= ctx.Hand.Count)
        {
            return Fail("消息索引无效");
        }

        MessageInstance target = ctx.Hand[handIndex];
        if (target == null || target.Data == null)
        {
            return Fail("消息资产为空");
        }

        MessageSO data = target.Data;
        DistanceFitState fit = data.EvaluateFit(ctx.CurrentDistance, ctx.MaxDistance, ctx.CurrentBarrier);
        if (fit == DistanceFitState.Locked)
        {
            return Fail("当前心防或距离未满足该消息的发送条件");
        }

        if (ctx.CurrentTokens < data.tokenCost)
        {
            return Fail($"Token 不足（需要 {data.tokenCost}，当前剩余 {ctx.CurrentTokens}）");
        }

        // 先从手牌移除，避免转化类效果误消耗自己
        ctx.RemoveFromHand(handIndex);
        ctx.SpendTokens(data.tokenCost);

        List<SessionEffect> effects = data.GetEffectsFor(fit);
        SessionContext.EffectBatchDelta delta = ctx.ExecuteEffects(effects);

        if (data.exhaustOnSend || ctx.ExhaustSentCards)
            ctx.MoveToExhaust(target);
        else
            ctx.MoveToDiscard(target);

        int retrieved = ctx.TryRetrieveReadyCoreDrafts();

        SendMessageResult res = new SendMessageResult
        {
            Success = true,
            SentMessage = target,
            FitState = fit,
            BarrierDelta = delta.BarrierDelta,
            StabilityDelta = delta.StabilityDelta,
            DistanceBefore = delta.DistanceBefore,
            DistanceAfter = delta.DistanceAfter,
            MessagesDrawn = delta.MessagesDrawn,
            ConsumedCount = delta.ConsumedCount,
            RetrievedCoreDraftCount = retrieved,
            TriggeredComplete = delta.TriggeredComplete,
            Summary = BuildSummary(target, fit, delta, retrieved)
        };

        if (delta.TriggeredComplete)
        {
            machine.TransitionTo(new SessionEndedState(SessionOutcome.Completed, SessionFailReason.None));
        }
        else if (ctx.CurrentStability <= 0)
        {
            machine.TransitionTo(new SessionEndedState(SessionOutcome.Failed, SessionFailReason.ConnectionBroken));
        }

        return res;
    }

    public DraftQueueCommitResult HandleCommitDraftQueue(SessionStateMachine machine, IReadOnlyList<int> handIndices, bool autoEndTurn)
    {
        SessionContext ctx = machine.Context;
        if (ctx.UsesFusion) return machine.CommitPlan(handIndices, null, null);
        DraftQueueCommitResult res = DraftQueueResolver.ExecuteQueue(ctx, handIndices);
        if (res == null || !res.Success)
            return res;

        if (res.TriggeredComplete)
        {
            machine.TransitionTo(new SessionEndedState(SessionOutcome.Completed, SessionFailReason.None));
            return res;
        }

        if (res.ConnectionBroken || ctx.CurrentStability <= 0)
        {
            res.ConnectionBroken = true;
            machine.TransitionTo(new SessionEndedState(SessionOutcome.Failed, SessionFailReason.ConnectionBroken));
            return res;
        }

        // 新战斗循环核心规则：单回合仅发送一次，结算完草稿队列后自动进入对方回应轮
        if (autoEndTurn)
        {
            if (ctx.DiscardHandOnEndTurn) ctx.DiscardAllHand();
            ctx.LastPartnerTurnResult = null;
            machine.TransitionTo(new PartnerTurnState());
            res.PartnerTurnResult = ctx.LastPartnerTurnResult;
        }

        return res;
    }

    public PartnerTurnResult HandleEndTurn(SessionStateMachine machine)
    {
        SessionContext ctx = machine.Context;
        if (ctx.ReadyForTruth) return null;
        if (ctx.DiscardHandOnEndTurn) ctx.DiscardAllHand();
        ctx.LastPartnerTurnResult = null;

        machine.TransitionTo(new PartnerTurnState());
        return ctx.LastPartnerTurnResult;
    }

    private static SendMessageResult Fail(string reason)
    {
        return new SendMessageResult
        {
            Success = false,
            FailureReason = reason,
            Summary = reason
        };
    }

    private static string BuildSummary(MessageInstance msg, DistanceFitState fit, SessionContext.EffectBatchDelta delta, int retrieved)
    {
        List<string> parts = new List<string>();
        if (fit == DistanceFitState.SweetSpot) parts.Add("最佳契合");
        else if (fit == DistanceFitState.Backlash) parts.Add("越界反噬");

        if (delta.BarrierDelta != 0) parts.Add($"心防 {(delta.BarrierDelta > 0 ? "+" : "")}{delta.BarrierDelta}");
        if (delta.StabilityDelta != 0) parts.Add($"稳定度 {(delta.StabilityDelta > 0 ? "+" : "")}{delta.StabilityDelta}");
        if (delta.DistanceAfter != delta.DistanceBefore) parts.Add($"距离 {delta.DistanceBefore}→{delta.DistanceAfter}");
        if (delta.MessagesDrawn > 0) parts.Add($"抽 {delta.MessagesDrawn} 条");
        if (delta.ConsumedCount > 0) parts.Add($"转化 {delta.ConsumedCount} 条杂讯");
        if (retrieved > 0) parts.Add("已自动检索核心草稿上手");
        if (delta.TriggeredComplete) parts.Add("核心真心已送达");

        string detail = parts.Count > 0 ? string.Join("，", parts) : "无数值变化";
        return $"[{msg.DisplayName}] {detail}";
    }
}
