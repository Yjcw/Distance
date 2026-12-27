using System.Collections.Generic;

/// <summary>对方回应结算轮状态：判定当前距离是否踩中危险区，执行对应原子效果并决定流转</summary>
public sealed class PartnerTurnState : ISessionState
{
    public SessionPhase Phase => SessionPhase.PartnerTurn;

    public void Enter(SessionStateMachine machine)
    {
        SessionContext ctx = machine.Context;
        PartnerIntentSO intent = ctx.CurrentIntent;

        bool hit = intent != null && intent.IsDanger(ctx.CurrentDistance, ctx.MaxDistance);
        List<SessionEffect> effects = intent == null
            ? null
            : (hit ? intent.onHitEffects : intent.onMissEffects);

        SessionContext.EffectBatchDelta delta = ctx.ExecuteEffects(effects);
        bool broken = !ctx.UsesFusion && ctx.CurrentStability <= 0;

        ctx.LastPartnerTurnResult = new PartnerTurnResult
        {
            Intent = intent,
            Hit = hit,
            StabilityDelta = delta.StabilityDelta,
            BarrierDelta = delta.BarrierDelta,
            DistanceBefore = delta.DistanceBefore,
            DistanceAfter = delta.DistanceAfter,
            InjectedCount = delta.InjectedCount,
            ConnectionBroken = broken,
            Summary = ctx.UsesFusion ? null : BuildSummary(intent, hit, delta)
        };

        ctx.ResolveNoise(ctx.LastPartnerTurnResult);

        if (broken)
        {
            machine.TransitionTo(new SessionEndedState(SessionOutcome.Failed, SessionFailReason.ConnectionBroken));
            return;
        }

        ctx.AdvanceIntentCursor();
        machine.TransitionTo(new AgentTurnState());
    }

    public void Exit(SessionStateMachine machine) { }

    public SendMessageResult HandleSendMessage(SessionStateMachine machine, int handIndex)
    {
        return new SendMessageResult { Success = false, FailureReason = "当前为对方回应阶段，暂不可发消息" };
    }

    public DraftQueueCommitResult HandleCommitDraftQueue(SessionStateMachine machine, IReadOnlyList<int> handIndices, bool autoEndTurn)
    {
        return new DraftQueueCommitResult { Success = false, FailureReason = "当前为对方回应阶段，暂不可发消息" };
    }

    public PartnerTurnResult HandleEndTurn(SessionStateMachine machine)
    {
        return null;
    }

    private static string BuildSummary(PartnerIntentSO intent, bool hit, SessionContext.EffectBatchDelta delta)
    {
        if (intent == null) return "对方保持沉默";
        if (!hit) return $"对方意图「{intent.displayName}」未命中（成功规避）";

        List<string> parts = new List<string>();
        if (delta.StabilityDelta != 0) parts.Add($"稳定度 {(delta.StabilityDelta > 0 ? "+" : "")}{delta.StabilityDelta}");
        if (delta.BarrierDelta != 0) parts.Add($"心防 {(delta.BarrierDelta > 0 ? "+" : "")}{delta.BarrierDelta}");
        if (delta.DistanceAfter != delta.DistanceBefore) parts.Add($"距离 {delta.DistanceBefore}→{delta.DistanceAfter}");
        if (delta.InjectedCount > 0) parts.Add($"塞入 {delta.InjectedCount} 条杂讯");

        string detail = parts.Count > 0 ? string.Join("，", parts) : "已触发";
        return $"对方「{intent.displayName}」命中：{detail}";
    }
}
