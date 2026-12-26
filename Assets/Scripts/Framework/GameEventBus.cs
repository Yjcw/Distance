using System;
using System.Collections.Generic;
using UnityEngine;

#region 核心游戏事件载荷（Struct 零 GC）

public readonly struct ConversationOpenedEvent
{
    public readonly string ConversationId;
    public readonly ConversationMode Mode;
    public readonly bool FirstTimeOpened;

    public ConversationOpenedEvent(string conversationId, ConversationMode mode, bool firstTimeOpened)
    {
        ConversationId = conversationId;
        Mode = mode;
        FirstTimeOpened = firstTimeOpened;
    }
}

public readonly struct IncomingMessageEvent
{
    public readonly string ConversationId;
    public readonly bool IsNewConversation;
    public readonly bool IsCurrentlyOpen;

    public IncomingMessageEvent(string conversationId, bool isNewConversation, bool isCurrentlyOpen)
    {
        ConversationId = conversationId;
        IsNewConversation = isNewConversation;
        IsCurrentlyOpen = isCurrentlyOpen;
    }
}

public readonly struct StoryFlagEvent
{
    public readonly string ConversationId;
    public readonly string Flag;

    public StoryFlagEvent(string conversationId, string flag)
    {
        ConversationId = conversationId;
        Flag = flag;
    }
}

public readonly struct BattleMessageSentEvent
{
    public readonly string ConversationId;
    public readonly SendMessageResult Result;
    public readonly bool ZeroBarrierJustUnlocked;

    public BattleMessageSentEvent(string conversationId, SendMessageResult result, bool zeroBarrierJustUnlocked)
    {
        ConversationId = conversationId;
        Result = result;
        ZeroBarrierJustUnlocked = zeroBarrierJustUnlocked;
    }
}

public readonly struct BattlePartnerTurnEvent
{
    public readonly string ConversationId;
    public readonly PartnerTurnResult Result;

    public BattlePartnerTurnEvent(string conversationId, PartnerTurnResult result)
    {
        ConversationId = conversationId;
        Result = result;
    }
}

public readonly struct BattleFinishedEvent
{
    public readonly string ConversationId;
    public readonly SessionOutcome Outcome;
    public readonly SessionFailReason FailReason;

    public BattleFinishedEvent(string conversationId, SessionOutcome outcome, SessionFailReason failReason)
    {
        ConversationId = conversationId;
        Outcome = outcome;
        FailReason = failReason;
    }
}

public readonly struct StageChangedEvent
{
    public readonly string StageId;
    public readonly string StageTitle;

    public StageChangedEvent(string stageId, string stageTitle)
    {
        StageId = stageId;
        StageTitle = stageTitle;
    }
}

public readonly struct ExternalLinkClickedEvent
{
    public readonly string LinkId;

    public ExternalLinkClickedEvent(string linkId)
    {
        LinkId = linkId;
    }
}

public readonly struct ContextClueCollectedEvent
{
    public readonly string ClueId;
    public readonly ContextClueEntry Entry;
    public readonly bool IsNewlyCollected;

    public ContextClueCollectedEvent(string clueId, ContextClueEntry entry, bool isNewlyCollected)
    {
        ClueId = clueId;
        Entry = entry;
        IsNewlyCollected = isNewlyCollected;
    }
}

public readonly struct ContextClueMountChangedEvent
{
    public readonly string ClueId;
    public readonly bool IsMounted;
    public readonly int TotalMountedCount;
    public readonly int TotalTurnCost;

    public ContextClueMountChangedEvent(string clueId, bool isMounted, int totalMountedCount, int totalTurnCost)
    {
        ClueId = clueId;
        IsMounted = isMounted;
        TotalMountedCount = totalMountedCount;
        TotalTurnCost = totalTurnCost;
    }
}

public readonly struct ContextClueDrawerRequestedEvent
{
    public readonly string FocusClueId;

    public ContextClueDrawerRequestedEvent(string focusClueId = null)
    {
        FocusClueId = focusClueId;
    }
}

public readonly struct ContextClueInterpretationRequestedEvent
{
    public readonly ContextClueEntry Entry;
    public readonly string SourceLabel;
    public readonly string SourceLinkId;

    public ContextClueInterpretationRequestedEvent(ContextClueEntry entry, string sourceLabel, string sourceLinkId)
    {
        Entry = entry;
        SourceLabel = sourceLabel;
        SourceLinkId = sourceLinkId;
    }
}

public readonly struct ContextClueInterpretationChangedEvent
{
    public readonly string ClueId;
    public readonly string InterpretationId;

    public ContextClueInterpretationChangedEvent(string clueId, string interpretationId)
    {
        ClueId = clueId;
        InterpretationId = interpretationId;
    }
}

#endregion

/// <summary>
/// 极简类型安全全局事件总线：
/// 负责解耦核心流程与横切系统（音效、动效、头像情绪差分、统计/存档、章节导演），
/// 后续扩展新系统只需 Subscribe 对应事件，无需修改核心控制器。
/// </summary>
public static class GameEventBus
{
    private static readonly Dictionary<Type, Delegate> Handlers = new Dictionary<Type, Delegate>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ClearAll()
    {
        Handlers.Clear();
    }

    public static void Subscribe<T>(Action<T> handler) where T : struct
    {
        if (handler == null) return;
        Type key = typeof(T);
        if (Handlers.TryGetValue(key, out Delegate existing))
            Handlers[key] = Delegate.Combine(existing, handler);
        else
            Handlers[key] = handler;
    }

    public static void Unsubscribe<T>(Action<T> handler) where T : struct
    {
        if (handler == null) return;
        Type key = typeof(T);
        if (!Handlers.TryGetValue(key, out Delegate existing)) return;

        Delegate remaining = Delegate.Remove(existing, handler);
        if (remaining == null) Handlers.Remove(key);
        else Handlers[key] = remaining;
    }

    public static void Publish<T>(T evt) where T : struct
    {
        if (!Handlers.TryGetValue(typeof(T), out Delegate del)) return;
        (del as Action<T>)?.Invoke(evt);
    }
}
