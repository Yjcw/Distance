using System;
using System.Collections.Generic;

/// <summary>
/// 对话状态机总管（标准状态模式）：
/// 持有 SessionContext 与当前 ISessionState，所有外部操作统一委托给当前状态处理。
/// </summary>
public sealed class SessionStateMachine
{
    public SessionContext Context { get; } = new SessionContext();
    public ISessionState CurrentState { get; private set; }
    public SessionPhase CurrentPhase => CurrentState != null ? CurrentState.Phase : SessionPhase.NotStarted;

    public event Action<SessionPhase, SessionPhase> PhaseChanged;

    public void StartSession(SessionCaseSO caseConfig, int? seed = null, SessionContextModifier modifier = null)
    {
        if (CurrentState != null)
        {
            CurrentState.Exit(this);
            CurrentState = null;
        }

        Context.Initialize(caseConfig, seed, modifier);
        TransitionTo(new AgentTurnState());
    }

    public void TransitionTo(ISessionState nextState)
    {
        SessionPhase previousPhase = CurrentPhase;
        CurrentState?.Exit(this);
        CurrentState = nextState;
        SessionPhase nextPhase = CurrentPhase;
        CurrentState?.Enter(this);
        PhaseChanged?.Invoke(previousPhase, nextPhase);
    }

    public MessagePreview PreviewMessage(int handIndex)
    {
        if (CurrentPhase != SessionPhase.AgentTurn) return null;
        return Context.PreviewMessage(handIndex);
    }

    public DraftQueuePreview PreviewDraftQueue(IReadOnlyList<int> handIndices)
    {
        if (CurrentPhase != SessionPhase.AgentTurn) return null;
        return DraftQueueResolver.SimulateQueue(Context, handIndices);
    }

    public SendMessageResult SendMessage(int handIndex)
    {
        if (CurrentState == null)
            return new SendMessageResult { Success = false, FailureReason = "会话尚未启动" };

        return CurrentState.HandleSendMessage(this, handIndex);
    }

    public DraftQueueCommitResult CommitDraftQueue(IReadOnlyList<int> handIndices, bool autoEndTurn = true)
    {
        if (CurrentState == null)
            return new DraftQueueCommitResult { Success = false, FailureReason = "会话尚未启动" };

        return CurrentState.HandleCommitDraftQueue(this, handIndices, autoEndTurn);
    }

    public PartnerTurnResult EndAgentTurn()
    {
        if (CurrentState == null) return null;
        return CurrentState.HandleEndTurn(this);
    }
}
