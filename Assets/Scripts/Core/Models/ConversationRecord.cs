using System;
using System.Collections.Generic;
using UnityEngine;

public enum ChatDeliveryState
{
    None,      // 非 Agent 消息或无需状态
    Sending,   // 发送中…
    Delivered, // 已送达
    Read       // ✓ 已读
}

/// <summary>单条历史聊天记录数据</summary>
public struct ChatLogEntry
{
    public const string TimestampSenderTag = "__TIME__";

    public ChatSenderRole Role;
    public string SenderName;
    public string Content;
    public ChatDeliveryState DeliveryState;
    public DateTime Timestamp;
    public bool HasTimestamp;

    public ChatLogEntry(
        ChatSenderRole role,
        string senderName,
        string content,
        ChatDeliveryState deliveryState = ChatDeliveryState.None,
        DateTime? timestamp = null)
    {
        Role = role;
        SenderName = senderName;
        Content = content;
        DeliveryState = deliveryState;
        HasTimestamp = timestamp.HasValue;
        Timestamp = timestamp ?? default;
    }

    /// <summary>用于界面渲染：居中时间戳会按当前故事时钟自动换算为“HH:mm / 昨天 HH:mm / 前天 HH:mm”</summary>
    public string GetDisplayContent()
    {
        if (Role == ChatSenderRole.System && SenderName == TimestampSenderTag && HasTimestamp)
            return GameClockService.FormatChatBubbleTimestamp(Timestamp);
        return Content;
    }
}

/// <summary>
/// 单个会话的独立运行时档案：
/// - 支持 ReadOnly / StoryChat / Battle 三种模式并可在同一联系人窗口内原地无损流转；
/// - 独立保存完整历史聊天记录、未读数、最新摘要与状态机进度。
/// </summary>
public sealed class ConversationRecord
{
    private readonly List<ChatLogEntry> chatHistory = new List<ChatLogEntry>();
    private int lastTimestampMinute = int.MinValue;

    public string ConversationId { get; }
    public ConversationMode Mode { get; private set; } = ConversationMode.ReadOnly;

    public SessionCaseSO CaseConfig { get; private set; }
    public StoryDialogueSO StoryConfig { get; private set; }
    public string CurrentStoryNodeId { get; private set; }
    public string ReadOnlyHint { get; private set; } = "该会话当前为只读状态 · 仅可回顾历史聊天记录";

    public string CustomContactName { get; private set; }
    public Sprite CustomAvatar { get; private set; }
    public bool HasOpenedOnce { get; set; }
    public bool BattleCompletionAcknowledged { get; set; }
    private string[] pendingOpeningLines;
    private string[] pendingStoryLines;
    private string pendingStoryEnterFlag;
    private string pendingStoryTerminalExitFlag;
    private bool pendingStoryBecomesReadOnly;
    private string pendingStoryReadOnlyHint;
    private readonly HashSet<int> triggeredBattleScripts = new HashSet<int>();
    public bool HasPendingOpeningLines => pendingOpeningLines != null && pendingOpeningLines.Length > 0;
    public bool HasPendingStoryLines => pendingStoryLines != null && pendingStoryLines.Length > 0;

    public bool CanDeliverInBackground => HasPendingStoryLines && pendingStoryBecomesReadOnly &&
        StoryConfig != null && StoryConfig.playInBackground;

    public bool HasTriggeredBattleScript(int ruleIndex) => triggeredBattleScripts.Contains(ruleIndex);
    public void MarkBattleScriptTriggered(int ruleIndex) => triggeredBattleScripts.Add(ruleIndex);

    public string[] ConsumePendingOpeningLines()
    {
        string[] lines = pendingOpeningLines;
        pendingOpeningLines = null;
        return lines;
    }

    public string[] ConsumePendingStoryOpening(
        out string enterFlag,
        out string terminalExitFlag,
        out bool becomesReadOnly,
        out string readOnlyHint)
    {
        string[] lines = pendingStoryLines;
        enterFlag = pendingStoryEnterFlag;
        terminalExitFlag = pendingStoryTerminalExitFlag;
        becomesReadOnly = pendingStoryBecomesReadOnly;
        readOnlyHint = pendingStoryReadOnlyHint;

        pendingStoryLines = null;
        pendingStoryEnterFlag = null;
        pendingStoryTerminalExitFlag = null;
        pendingStoryBecomesReadOnly = false;
        pendingStoryReadOnlyHint = null;
        return lines;
    }

    public void FinalizePendingStoryReadOnly(string hint)
    {
        Mode = ConversationMode.ReadOnly;
        if (!string.IsNullOrWhiteSpace(hint))
            ReadOnlyHint = hint;
    }
    public string AppliedClueSignature { get; private set; } = string.Empty;
    public IReadOnlyList<ContextClueEntry> AppliedBattleClues => appliedBattleClues;
    private readonly List<ContextClueEntry> appliedBattleClues = new List<ContextClueEntry>();

    public SessionStateMachine StateMachine { get; } = new SessionStateMachine();
    public IReadOnlyList<ChatLogEntry> ChatHistory => chatHistory;
    public int UnreadCount { get; private set; }
    public string LastPreviewText { get; private set; } = string.Empty;
    public string LastMessageTimeText { get; private set; } = string.Empty;
    public DateTime LastMessageDateTime { get; private set; }
    public bool HasLastMessageTime { get; private set; }

    /// <summary>动态计算左侧会话列表右上角时间（跨午夜自动从 HH:mm 变为 昨天 / 前天 / MM/dd）</summary>
    public string GetDisplayLastMessageTime()
    {
        if (HasLastMessageTime)
            return GameClockService.FormatSidebarTimestamp(LastMessageDateTime);
        return string.IsNullOrWhiteSpace(LastMessageTimeText)
            ? GameClockService.CurrentTimeText
            : LastMessageTimeText;
    }

    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(CustomContactName)) return CustomContactName;
            if (CaseConfig != null) return CaseConfig.DisplayContactName;
            if (StoryConfig != null && !string.IsNullOrWhiteSpace(StoryConfig.defaultContactName))
                return StoryConfig.defaultContactName;
            return ConversationId;
        }
    }

    public Sprite Avatar
    {
        get
        {
            if (CustomAvatar != null) return CustomAvatar;
            if (CaseConfig != null && CaseConfig.contactAvatar != null) return CaseConfig.contactAvatar;
            if (StoryConfig != null && StoryConfig.defaultContactAvatar != null) return StoryConfig.defaultContactAvatar;
            return null;
        }
    }

    public string AgentName => !string.IsNullOrWhiteSpace(StoryConfig?.agentName) ? StoryConfig.agentName : "我";

    public List<StoryReplyOption> VisibleReplies =>
        CurrentStoryNode?.replyOptions?.FindAll(option => option != null && StoryProgress.Allows(option.requiresKey));

    public StoryDialogueNode CurrentStoryNode =>
        Mode == ConversationMode.StoryChat && StoryConfig != null
            ? StoryConfig.FindNode(CurrentStoryNodeId)
            : null;

    public ConversationRecord(
        string conversationId,
        string contactName = null,
        Sprite contactAvatar = null,
        SessionCaseSO caseConfig = null,
        StoryDialogueSO storyConfig = null)
    {
        CaseConfig = caseConfig;
        StoryConfig = storyConfig;
        CustomContactName = contactName;
        CustomAvatar = contactAvatar;

        ConversationId = !string.IsNullOrWhiteSpace(conversationId)
            ? conversationId
            : (caseConfig != null && !string.IsNullOrWhiteSpace(caseConfig.caseId)
                ? caseConfig.caseId
                : (storyConfig != null && !string.IsNullOrWhiteSpace(storyConfig.storyId)
                    ? storyConfig.storyId
                    : "session"));
    }

    public ConversationRecord(SessionCaseSO caseConfig, string overrideId = null)
        : this(
            !string.IsNullOrWhiteSpace(overrideId) ? overrideId : caseConfig?.caseId,
            caseConfig != null ? caseConfig.DisplayContactName : null,
            caseConfig != null ? caseConfig.contactAvatar : null,
            caseConfig,
            null)
    {
    }

    /// <summary>初始化或切入只读模式（保留已有记录或写入初始内容）</summary>
    public void EnterReadOnlyMode(string hint, string initialNoticeMessage = null, bool markUnread = false, bool clearHistory = false)
    {
        if (clearHistory)
        {
            chatHistory.Clear();
            UnreadCount = 0;
        }

        Mode = ConversationMode.ReadOnly;
        if (!string.IsNullOrWhiteSpace(hint))
            ReadOnlyHint = hint;

        if (!string.IsNullOrWhiteSpace(initialNoticeMessage))
        {
            AppendChat(ChatSenderRole.Partner, DisplayName, initialNoticeMessage, isCurrentlyOpen: !markUnread);
        }
        else if (string.IsNullOrWhiteSpace(LastPreviewText))
        {
            LastPreviewText = ReadOnlyHint;
        }
    }

    /// <summary>初始化或原地切入轻互动剧情聊天模式（返回进入首节点时触发的标记，若有）</summary>
    public string EnterStoryMode(StoryDialogueSO story, bool markUnread = false, bool clearHistory = false, string openingOverride = null, bool deferOpeningLines = false)
    {
        return EnterStoryMode(story, out _, markUnread, clearHistory, openingOverride, deferOpeningLines);
    }

    /// <summary>初始化或原地切入轻互动剧情聊天模式（若首节点无回复选项，同时输出其 onExitFlag）</summary>
    public string EnterStoryMode(StoryDialogueSO story, out string terminalExitFlag, bool markUnread = false, bool clearHistory = false, string openingOverride = null, bool deferOpeningLines = false)
    {
        terminalExitFlag = null;
        pendingStoryLines = null;
        pendingStoryEnterFlag = null;
        pendingStoryTerminalExitFlag = null;
        pendingStoryBecomesReadOnly = false;
        pendingStoryReadOnlyHint = null;

        if (clearHistory)
        {
            chatHistory.Clear();
            UnreadCount = 0;
        }

        if (story != null)
            StoryConfig = story;

        Mode = ConversationMode.StoryChat;
        CurrentStoryNodeId = StoryConfig != null ? StoryConfig.entryNodeId : null;

        StoryDialogueNode entry = CurrentStoryNode;
        if (deferOpeningLines)
        {
            List<string> lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(openingOverride))
            {
                lines.Add(openingOverride);
            }
            else if (entry != null && entry.partnerLines != null)
            {
                for (int i = 0; i < entry.partnerLines.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(entry.partnerLines[i]))
                        lines.Add(entry.partnerLines[i]);
                }
            }

            if (lines.Count > 0)
            {
                pendingStoryLines = lines.ToArray();
                pendingStoryEnterFlag = entry?.onEnterFlag;
                bool noOptions = entry != null && (entry.replyOptions == null || entry.replyOptions.Count == 0);
                pendingStoryBecomesReadOnly = noOptions;
                pendingStoryReadOnlyHint = noOptions ? entry.readOnlyHintWhenNoOptions : null;
                pendingStoryTerminalExitFlag = noOptions ? entry.onExitFlag : null;

                LastPreviewText = ExternalLinkRegistry.FormatPreviewText(lines[0]);
                if (markUnread && !CanDeliverInBackground)
                    UnreadCount = Mathf.Max(1, UnreadCount + 1);
                return null;
            }
        }

        if (!string.IsNullOrWhiteSpace(openingOverride))
        {
            AppendChat(ChatSenderRole.Partner, DisplayName, openingOverride, isCurrentlyOpen: !markUnread);
        }

        if (entry != null)
        {
            if (string.IsNullOrWhiteSpace(openingOverride))
                AppendStoryPartnerLines(entry, isCurrentlyOpen: !markUnread);

            if (entry.replyOptions == null || entry.replyOptions.Count == 0)
            {
                Mode = ConversationMode.ReadOnly;
                if (!string.IsNullOrWhiteSpace(entry.readOnlyHintWhenNoOptions))
                    ReadOnlyHint = entry.readOnlyHintWhenNoOptions;
                terminalExitFlag = entry.onExitFlag;
            }
            return entry.onEnterFlag;
        }

        return null;
    }

    /// <summary>推进剧情对话到指定节点（返回目标节点的 onEnterFlag，若有）</summary>
    public string AdvanceStoryNode(string nextNodeId, bool isCurrentlyOpen)
    {
        string flag = AdvanceStoryNodeDeferred(nextNodeId, out string[] pendingLines, out _);
        if (pendingLines != null)
        {
            for (int i = 0; i < pendingLines.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(pendingLines[i]))
                    AppendChat(ChatSenderRole.Partner, DisplayName, pendingLines[i], isCurrentlyOpen);
            }
        }
        return flag;
    }

    /// <summary>推进剧情节点状态但不立即写入对方台词，交由表现层按“正在输入…”节奏逐条推送</summary>
    public string AdvanceStoryNodeDeferred(string nextNodeId, out string[] pendingPartnerLines)
    {
        return AdvanceStoryNodeDeferred(nextNodeId, out pendingPartnerLines, out _);
    }

    /// <summary>推进剧情节点状态；若目标节点无回复选项（对话结束），额外输出目标节点的 onExitFlag</summary>
    public string AdvanceStoryNodeDeferred(string nextNodeId, out string[] pendingPartnerLines, out string terminalExitFlag)
    {
        pendingPartnerLines = null;
        terminalExitFlag = null;
        if (StoryConfig == null) return null;
        StoryDialogueNode next = StoryConfig.FindNode(nextNodeId);
        if (next == null)
        {
            Mode = ConversationMode.ReadOnly;
            return null;
        }

        CurrentStoryNodeId = next.nodeId;
        pendingPartnerLines = next.partnerLines;

        if (next.replyOptions == null || next.replyOptions.Count == 0)
        {
            Mode = ConversationMode.ReadOnly;
            if (!string.IsNullOrWhiteSpace(next.readOnlyHintWhenNoOptions))
                ReadOnlyHint = next.readOnlyHintWhenNoOptions;
            terminalExitFlag = next.onExitFlag;
        }

        return next.onEnterFlag;
    }

    /// <summary>初始化或原地切入心距对战模式（clearHistory=false 时保留战前寒暄记录！）</summary>
    public void EnterBattleMode(
        SessionCaseSO battleCase,
        string incomingOpeningOverride = null,
        bool markOpeningAsUnread = false,
        bool clearHistory = false,
        bool deferOpeningLines = false)
    {
        if (battleCase != null)
            CaseConfig = battleCase;

        if (CaseConfig == null) return;

        if (clearHistory)
        {
            chatHistory.Clear();
            UnreadCount = 0;
            lastTimestampMinute = int.MinValue;
            LastPreviewText = string.Empty;
        }

        Mode = ConversationMode.Battle;
        BattleCompletionAcknowledged = false;
        pendingOpeningLines = null;
        triggeredBattleScripts.Clear();
        appliedBattleClues.Clear();
        SessionContextModifier modifier = ContextClueManager.BuildModifierForCase(CaseConfig, out List<ContextClueEntry> mountedClues);
        if (mountedClues != null && mountedClues.Count > 0)
            appliedBattleClues.AddRange(mountedClues);
        AppliedClueSignature = ContextClueManager.BuildMountedSignature(CaseConfig);

        StateMachine.StartSession(CaseConfig, modifier: modifier);

        if (!string.IsNullOrWhiteSpace(CaseConfig.briefingText))
        {
            string briefing = CaseConfig.briefingText;
            if (CaseConfig.UsesFusion && StateMachine.Context.MaxContextTurns != CaseConfig.maxContextTurns)
                briefing = briefing.Replace($"{CaseConfig.maxContextTurns} 轮内", $"{StateMachine.Context.MaxContextTurns} 轮内");
            chatHistory.Add(new ChatLogEntry(ChatSenderRole.System, "任务简报", briefing));
            if (string.IsNullOrWhiteSpace(LastPreviewText))
                LastPreviewText = briefing;
        }

        if (appliedBattleClues.Count > 0)
        {
            List<string> noteParts = new List<string>(appliedBattleClues.Count);
            for (int i = 0; i < appliedBattleClues.Count; i++)
            {
                ContextClueEntry c = appliedBattleClues[i];
                ClueInterpretationEntry interp = ContextClueManager.GetSelectedInterpretation(c);
                if (interp != null)
                {
                    if (!string.IsNullOrWhiteSpace(interp.battleOpeningNote))
                        noteParts.Add(interp.battleOpeningNote);
                    else
                        noteParts.Add($"【{c.DisplayTitle} · {interp.DisplayStanceName}】（{interp.FormatEffectSummary()}）");

                    if (!string.IsNullOrWhiteSpace(interp.emitFlag))
                        GameEventBus.Publish(new StoryFlagEvent(ConversationId, interp.emitFlag.Trim()));
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(c.battleOpeningNote))
                        noteParts.Add(c.battleOpeningNote);
                    else
                        noteParts.Add($"【{c.DisplayTitle}】（{c.FormatEffectSummary()}）");

                    if (!string.IsNullOrWhiteSpace(c.emitFlag))
                        GameEventBus.Publish(new StoryFlagEvent(ConversationId, c.emitFlag.Trim()));
                }
            }

            string turnDesc = CaseConfig.UsesFusion ? $"已带入「{appliedBattleClues[0].DisplayTitle}」" : StateMachine.Context.BaseMaxContextTurns > 0
                ? $"上下文窗口 {StateMachine.Context.BaseMaxContextTurns} → {StateMachine.Context.MaxContextTurns} 轮"
                : $"已载入 {appliedBattleClues.Count} 条情报";
            chatHistory.Add(new ChatLogEntry(
                ChatSenderRole.System,
                "外部上下文",
                $"{turnDesc} · {string.Join("；", noteParts)}"));
        }

        chatHistory.Add(new ChatLogEntry(
            ChatSenderRole.System,
            "",
            $"—— 进入心距深度沟通 · 第 {StateMachine.Context.CurrentContextTurn} 轮上下文（轨道 0~{StateMachine.Context.MaxDistance}）——"));

        string[] openingLines = !string.IsNullOrWhiteSpace(incomingOpeningOverride)
            ? new[] { incomingOpeningOverride }
            : CaseConfig.GetOpeningPartnerLines();

        if (openingLines != null && openingLines.Length > 0)
        {
            if (deferOpeningLines)
            {
                pendingOpeningLines = openingLines;
                if (string.IsNullOrWhiteSpace(LastPreviewText))
                    LastPreviewText = openingLines[0];
                if (markOpeningAsUnread)
                    UnreadCount = Mathf.Max(1, UnreadCount + 1);
            }
            else
            {
                for (int i = 0; i < openingLines.Length; i++)
                {
                    string line = openingLines[i];
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    chatHistory.Add(new ChatLogEntry(ChatSenderRole.Partner, DisplayName, line));
                    LastPreviewText = line;
                }
                if (markOpeningAsUnread)
                    UnreadCount = Mathf.Max(openingLines.Length, UnreadCount + openingLines.Length);
            }
        }
        else if (string.IsNullOrWhiteSpace(LastPreviewText))
        {
            LastPreviewText = "点击进入心距沟通…";
        }
    }

    /// <summary>向后兼容旧版：重置当前 Battle 对战</summary>
    public void StartOrRestart(string incomingOpeningOverride = null, bool markOpeningAsUnread = false)
    {
        EnterBattleMode(CaseConfig, incomingOpeningOverride, markOpeningAsUnread, clearHistory: true);
    }

    /// <summary>尝试在聊天流中插入仿微信居中的轻量时间戳（首次发言或间隔 >= 3 故事分钟，记录真实 DateTime 以支持跨天动态换算）</summary>
    public bool TryInsertTimeStampIfNeeded(out string insertedTimeText)
    {
        insertedTimeText = null;
        int nowMin = GameClockService.TotalMinutes;
        if (lastTimestampMinute != int.MinValue && Mathf.Abs(nowMin - lastTimestampMinute) < 3)
            return false;

        lastTimestampMinute = nowMin;
        DateTime now = GameClockService.CurrentDateTime;
        insertedTimeText = GameClockService.FormatChatBubbleTimestamp(now);
        chatHistory.Add(new ChatLogEntry(ChatSenderRole.System, ChatLogEntry.TimestampSenderTag, insertedTimeText, ChatDeliveryState.None, now));
        return true;
    }

    public void AppendChat(ChatSenderRole role, string senderName, string content, bool isCurrentlyOpen, bool updatePreview = true, ChatDeliveryState deliveryState = ChatDeliveryState.None)
    {
        if (string.IsNullOrEmpty(content)) return;

        bool isRealDialogue = role == ChatSenderRole.Partner || role == ChatSenderRole.Agent;
        if (isRealDialogue)
        {
            TryInsertTimeStampIfNeeded(out _);
            LastMessageDateTime = GameClockService.CurrentDateTime;
            HasLastMessageTime = true;
            LastMessageTimeText = GameClockService.CurrentTimeText;
        }

        if (role == ChatSenderRole.Partner)
            MarkAllAgentMessagesRead();

        chatHistory.Add(new ChatLogEntry(role, senderName, content, deliveryState));

        if (updatePreview && !content.StartsWith("——"))
        {
            string preview = ExternalLinkRegistry.FormatPreviewText(content);
            LastPreviewText = role == ChatSenderRole.Agent ? $"[{AgentName}] {preview}" : preview;
        }

        if (updatePreview && !isCurrentlyOpen && role != ChatSenderRole.Agent && !content.StartsWith("——"))
        {
            UnreadCount++;
        }
    }

    // 精确替换被撤回的那条历史气泡。重新打开聊天时也不会重新显示原文。
    public bool RecallPartnerLine(string original, string sender)
    {
        for (int i = chatHistory.Count - 1; i >= 0; i--)
        {
            var item = chatHistory[i];
            if (item.Role != ChatSenderRole.Partner ||
                ChatMarkupHelper.StripInlineMarkupForPlainText(item.Content) != original) continue;
            var notice = sender + "撤回了一条消息";
            chatHistory[i] = new ChatLogEntry(ChatSenderRole.System, "", notice);
            if (i == chatHistory.Count - 1) LastPreviewText = notice;
            return true;
        }
        return false;
    }

    public void UpdateLastAgentDeliveryState(ChatDeliveryState state)
    {
        for (int i = chatHistory.Count - 1; i >= 0; i--)
        {
            if (chatHistory[i].Role == ChatSenderRole.Agent)
            {
                ChatLogEntry entry = chatHistory[i];
                entry.DeliveryState = state;
                chatHistory[i] = entry;
                return;
            }
        }
    }

    public void MarkAllAgentMessagesRead()
    {
        for (int i = chatHistory.Count - 1; i >= 0; i--)
        {
            if (chatHistory[i].Role == ChatSenderRole.Agent && chatHistory[i].DeliveryState != ChatDeliveryState.Read)
            {
                ChatLogEntry entry = chatHistory[i];
                entry.DeliveryState = ChatDeliveryState.Read;
                chatHistory[i] = entry;
            }
        }
    }

    public void MarkRead()
    {
        UnreadCount = 0;
    }

    private void AppendStoryPartnerLines(StoryDialogueNode node, bool isCurrentlyOpen)
    {
        if (node == null || node.partnerLines == null) return;
        for (int i = 0; i < node.partnerLines.Length; i++)
        {
            string line = node.partnerLines[i];
            if (!string.IsNullOrWhiteSpace(line))
                AppendChat(ChatSenderRole.Partner, DisplayName, line, isCurrentlyOpen);
        }
    }
}
