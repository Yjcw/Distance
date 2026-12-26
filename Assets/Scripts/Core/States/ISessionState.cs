using System.Collections.Generic;

/// <summary>状态模式接口：每个对话阶段独立实现自己的进入、退出与操作响应</summary>
public interface ISessionState
{
    SessionPhase Phase { get; }
    void Enter(SessionStateMachine machine);
    void Exit(SessionStateMachine machine);
    SendMessageResult HandleSendMessage(SessionStateMachine machine, int handIndex);
    DraftQueueCommitResult HandleCommitDraftQueue(SessionStateMachine machine, IReadOnlyList<int> handIndices, bool autoEndTurn);
    PartnerTurnResult HandleEndTurn(SessionStateMachine machine);
}
