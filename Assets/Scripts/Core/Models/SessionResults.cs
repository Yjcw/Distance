using System.Collections.Generic;

/// <summary>悬停某条待发消息时的无副作用预览结果</summary>
public sealed class MessagePreview
{
    public bool CanSend { get; set; }
    public bool CanAfford { get; set; }
    public DistanceFitState FitState { get; set; }
    public int PredictedDistance { get; set; }
    public int PredictedBarrierDelta { get; set; }
    public bool PredictedDistanceIsDanger { get; set; }
}

/// <summary>草稿队列中单个槽位的动态算费与状态预测</summary>
public sealed class DraftSlotPreview
{
    public int QueueSlotIndex { get; set; }
    public int From, To;
    public int ClueBarrierBonus;
    public int HandIndex { get; set; }
    public MessageInstance Message { get; set; }
    public int PacketIndex { get; set; }
    public DistanceFitState FitState { get; set; }
    public int TokenCost { get; set; }
    public int TokenDeltaAfterCard { get; set; }
    public int RemainingTokensAfter { get; set; }
    public bool HasTokenDeficit { get; set; }
    public int DeficitAmount { get; set; }
    public bool IsLocked { get; set; }
}

/// <summary>草稿队列合并后的单条发送气泡预览</summary>
public sealed class DraftPacketPreview
{
    public int PacketIndex { get; set; }
    public CardColor PrimaryColor { get; set; }
    public bool IsMerged => Slots.Count >= 2;
    public List<DraftSlotPreview> Slots { get; } = new List<DraftSlotPreview>();
    public int BarrierBefore { get; set; }
    public int DistanceBefore { get; set; }
    public int DistanceAfter { get; set; }
    public int BarrierDelta { get; set; }
    public int StabilityDelta { get; set; }
    public int RemainingTokensAfterPacket { get; set; }
    public bool ShieldApplied { get; set; }
    public bool GrantsNextShield { get; set; }
    public bool TriggeredComplete { get; set; }
    public List<int> SkippedDangerTiles { get; } = new List<int>();
    public List<string> Notices { get; } = new List<string>();
}

/// <summary>整条待发草稿队列的无副作用模拟预览（DraftQueueBarView 与状态机共用）</summary>
public sealed class DraftQueuePreview
{
    public List<DraftSlotPreview> Slots { get; } = new List<DraftSlotPreview>();
    public List<DraftPacketPreview> Packets { get; } = new List<DraftPacketPreview>();
    public int StartDistance { get; set; }
    public int PredictedDistance { get; set; }
    public int PredictedBarrierDelta { get; set; }
    public int PredictedBarrierAfter { get; set; }
    public int PredictedStabilityDelta { get; set; }
    public int PredictedStabilityAfter { get; set; }
    public int StartTokens { get; set; }
    public int MaxTokens { get; set; }
    public int RemainingTokens { get; set; }
    public int TotalTokenSpent { get; set; }
    public int TotalTokenRefunded { get; set; }
    public bool HasTokenDeficit { get; set; }
    public bool HasLockedCard { get; set; }
    public bool PredictedDistanceIsDanger { get; set; }
    public bool WillTriggerComplete { get; set; }
    public List<int> SkippedDangerTiles { get; } = new List<int>();
    public List<string> TriggeredTraitNotices { get; } = new List<string>();

    public int DropCount;
    public int DropCost, DropSaving;
    public int ClueSlot = -1;
    public bool NeedsConsumption;
    public string PlanError;
    public bool CanCommit => (Slots.Count > 0 || DropCount > 0) && string.IsNullOrEmpty(PlanError) && !HasTokenDeficit && !HasLockedCard;
}

/// <summary>队列正式发送时单条气泡的结算明细</summary>
public sealed class DraftPacketExecutionResult
{
    public int PacketIndex { get; set; }
    public CardColor PrimaryColor { get; set; }
    public bool IsMerged => SentMessages.Count >= 2;
    public List<MessageInstance> SentMessages { get; } = new List<MessageInstance>();
    public DistanceFitState HighlightFitState { get; set; } = DistanceFitState.Normal;
    public string CombinedAgentLine { get; set; }
    public string PartnerReplyLine { get; set; }
    public int DistanceBefore { get; set; }
    public int DistanceAfter { get; set; }
    public int BarrierDelta { get; set; }
    public int StabilityDelta { get; set; }
    public int MessagesDrawn { get; set; }
    public int NextTurnBonusDraw { get; set; }
    public int ConsumedCount { get; set; }
    public bool TriggeredComplete { get; set; }
    public List<int> SkippedDangerTiles { get; } = new List<int>();
    public List<string> Notices { get; } = new List<string>();
    public string Summary { get; set; }
}

/// <summary>整条待发草稿队列提交结算总回执（含可选自动触发的对方回应轮结果）</summary>
public sealed class DraftQueueCommitResult
{
    public bool Success { get; set; }
    public string FailureReason { get; set; }
    public List<DraftPacketExecutionResult> PacketResults { get; } = new List<DraftPacketExecutionResult>();
    public int DistanceBefore { get; set; }
    public int DistanceAfter { get; set; }
    public int TotalBarrierDelta { get; set; }
    public int TotalStabilityDelta { get; set; }
    public int RetrievedCoreDraftCount { get; set; }
    public bool ZeroBarrierJustUnlocked { get; set; }
    public bool TriggeredComplete { get; set; }
    public bool ConnectionBroken { get; set; }
    public PartnerTurnResult PartnerTurnResult { get; set; }
    public string Summary { get; set; }
}

/// <summary>Agent 发送一条消息后的结算回执</summary>
public sealed class SendMessageResult
{
    public bool Success { get; set; }
    public string FailureReason { get; set; }
    public MessageInstance SentMessage { get; set; }
    public DistanceFitState FitState { get; set; }
    public int BarrierDelta { get; set; }
    public int StabilityDelta { get; set; }
    public int DistanceBefore { get; set; }
    public int DistanceAfter { get; set; }
    public int MessagesDrawn { get; set; }
    public int ConsumedCount { get; set; }
    public int RetrievedCoreDraftCount { get; set; }
    public bool TriggeredComplete { get; set; }
    public string Summary { get; set; }
}

/// <summary>对方回应轮结算回执</summary>
public sealed class PartnerTurnResult
{
    public string ExtraReply { get; set; }
    public string Reply => ExtraReply ?? (Intent == null ? null : (Hit ? Intent.hitReplyLine : Intent.missReplyLine));
    public PartnerIntentSO Intent { get; set; }
    public bool Hit { get; set; }
    public int StabilityDelta { get; set; }
    public int BarrierDelta { get; set; }
    public int DistanceBefore { get; set; }
    public int DistanceAfter { get; set; }
    public int InjectedCount { get; set; }
    public bool ConnectionBroken { get; set; }
    public string Summary { get; set; }
}
