/// <summary>单场对话会话的结局状态</summary>
public enum SessionOutcome
{
    Ongoing,   // 对话进行中
    Completed, // 达成理解，成功发出核心真心话
    Failed     // 对话中断或超时失败
}

/// <summary>对话失败原因</summary>
public enum SessionFailReason
{
    None,
    ConnectionBroken, // 连接稳定度/对话耐心归零（对话破裂）
    ContextOverflow   // 上下文窗口轮数耗尽（超时/记忆截断）
}

/// <summary>状态机当前所处阶段</summary>
public enum SessionPhase
{
    NotStarted,
    AgentTurn,   // 玩家扮演的 Agent 操作轮
    PartnerTurn, // 对话对象回应轮
    Ended        // 会话结束
}

/// <summary>消息的直观功能分类（替代抽象的 C1/C2）</summary>
public enum MessageCategory
{
    Approach,  // 试探与拉近
    Retreat,   // 留白与退让
    Resonate,  // 共鸣与直击
    Transform, // 语义对齐 / 转化杂讯
    CoreDraft, // 用户未发送的核心真心草稿（每关可不同）
    Noise      // 情绪/上下文杂讯（对方塞来的敷衍或防御话术）
}

/// <summary>某条消息在当前心理距离下的契合度</summary>
public enum DistanceFitState
{
    SweetSpot, // 恰到好处（甜蜜点强化）
    Normal,    // 普通效果
    Backlash,  // 越界反噬（说早了或太生分）
    Locked     // 条件未满足，暂不可发送
}

/// <summary>界面视图模式</summary>
public enum VisualMode
{
    Whitebox,
    ChatWindow
}
