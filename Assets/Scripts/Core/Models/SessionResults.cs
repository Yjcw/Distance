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
