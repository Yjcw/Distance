/// <summary>会话终态：记录胜负结局与失败原因，拦截后续一切操作直到重新开局</summary>
public sealed class SessionEndedState : ISessionState
{
    private readonly SessionOutcome outcome;
    private readonly SessionFailReason failReason;

    public SessionPhase Phase => SessionPhase.Ended;

    public SessionEndedState(SessionOutcome outcome, SessionFailReason failReason)
    {
        this.outcome = outcome;
        this.failReason = failReason;
    }

    public void Enter(SessionStateMachine machine)
    {
        machine.Context.Outcome = outcome;
        machine.Context.FailReason = failReason;
    }

    public void Exit(SessionStateMachine machine) { }

    public SendMessageResult HandleSendMessage(SessionStateMachine machine, int handIndex)
    {
        return new SendMessageResult { Success = false, FailureReason = "会话已结束" };
    }

    public DraftQueueCommitResult HandleCommitDraftQueue(SessionStateMachine machine, System.Collections.Generic.IReadOnlyList<int> handIndices, bool autoEndTurn)
    {
        return new DraftQueueCommitResult { Success = false, FailureReason = "会话已结束" };
    }

    public PartnerTurnResult HandleEndTurn(SessionStateMachine machine)
    {
        return null;
    }
}
